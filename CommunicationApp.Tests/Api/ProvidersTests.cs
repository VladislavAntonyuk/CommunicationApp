using System.Net;
using System.Net.Http.Json;
using CommunicationApp.Tests.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Shared.Api;

namespace CommunicationApp.Tests.Api;

public sealed class ProvidersTests(PostgresFixture postgres) : ApiTest(postgres)
{
    [Fact]
    public async Task Get_NothingSaved_ReturnsReceivingProvidersEnabled()
    {
        var providers = await Get(Client);

        Assert.Equal(new[] { Target.Telegram }, providers.Select(x => x.Target).ToArray());
        Assert.All(providers, x => Assert.True(x.Enabled));
    }

    [Fact]
    public async Task Get_ReturnsTargetAsName()
    {
        var json = await Client.GetStringAsync("/providers", TestContext.Current.CancellationToken);

        Assert.Contains("\"target\":\"Telegram\"", json);
    }

    [Fact]
    public async Task Put_SwitchOff_ProviderIsDisabled()
    {
        await Put("Telegram", false);

        Assert.False((await Get(Client)).Single(x => x.Target == Target.Telegram).Enabled);
    }

    [Fact]
    public async Task Put_SwitchOffThenOn_ProviderIsEnabled()
    {
        await Put("Telegram", false);

        await Put("Telegram", true);

        Assert.True((await Get(Client)).Single(x => x.Target == Target.Telegram).Enabled);
    }

    [Fact]
    public async Task Put_SameValueTwice_Succeeds()
    {
        await Put("Telegram", false);

        await Put("Telegram", false);

        Assert.False((await Get(Client)).Single(x => x.Target == Target.Telegram).Enabled);
    }

    [Fact]
    public async Task Put_SwitchOff_OtherUserStillEnabled()
    {
        var otherUser = Factory.CreateClient().Authorized(Factory.Services, ApiFactory.OtherPhoneNumber);
        await Put("Telegram", false);

        var providers = await Get(otherUser);

        Assert.True(providers.Single(x => x.Target == Target.Telegram).Enabled);
    }

    [Fact]
    public async Task Put_OtherUserSwitchesOn_ThisUserStillDisabled()
    {
        var otherUser = Factory.CreateClient().Authorized(Factory.Services, ApiFactory.OtherPhoneNumber);
        await Put("Telegram", false);

        (await otherUser.PutAsJsonAsync("/providers/Telegram", new ProviderSwitch(true), TestContext.Current.CancellationToken)).EnsureSuccessStatusCode();

        Assert.False((await Get(Client)).Single(x => x.Target == Target.Telegram).Enabled);
    }

    [Theory]
    [InlineData("Slack", "Slack does not receive messages")]
    [InlineData("Email", "Email does not receive messages")]
    [InlineData("Teams", "Teams does not receive messages")]
    [InlineData("99", "99 does not receive messages")]
    public async Task Put_ProviderWithoutListener_ReturnsBadRequest(string target, string expectedDetail)
    {
        var response = await Client.PutAsJsonAsync($"/providers/{target}", new ProviderSwitch(false), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal(expectedDetail, problem?.Detail);
    }

    [Fact]
    public async Task Put_UnknownTarget_ReturnsBadRequest()
    {
        var response = await Client.PutAsJsonAsync("/providers/Viber", new ProviderSwitch(false), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Theory]
    [InlineData("12345", "hash", true)]
    [InlineData("0", "hash", false)]
    [InlineData("", "hash", false)]
    [InlineData("12345", "", false)]
    public async Task Get_TelegramConfigured_DependsOnSettings(string appId, string appHash, bool expected)
    {
        var factory = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Telegram:AppId", appId);
            builder.UseSetting("Telegram:AppHash", appHash);
        });
        var client = factory.CreateClient().Authorized(factory.Services);

        var providers = await Get(client);

        Assert.Equal(expected, providers.Single(x => x.Target == Target.Telegram).Configured);
    }


    [Fact]
    public async Task Send_ProviderSwitchedOff_MessageIsNotPublished()
    {
        await Put("Telegram", false);

        await Send("Telegram|1|hello");

        Assert.Empty(Factory.Publisher.Published);
    }


    [Fact]
    public async Task Send_ProviderSwitchedBackOn_NewMessagesArePublished()
    {
        await Put("Telegram", false);
        await Send("Telegram|1|while off");
        await Put("Telegram", true);

        await Send("Telegram|1|after on");

        Assert.Equal(new[] { "Telegram|1|after on" }, Factory.Publisher.Published);
    }

    private Task Send(string text) => Factory.SendSms(new Message(text));

    private static async Task<List<ProviderStatus>> Get(HttpClient client)
    {
        return await client.GetFromJsonAsync<List<ProviderStatus>>("/providers", TestContext.Current.CancellationToken) ?? [];
    }

    private async Task Put(string target, bool enabled)
    {
        var response = await Client.PutAsJsonAsync($"/providers/{target}", new ProviderSwitch(enabled), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
