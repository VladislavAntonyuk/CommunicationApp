using System.Net;
using System.Net.Http.Json;
using CommunicationApi.Services;
using CommunicationApi.Services.Telegram;
using CommunicationApp.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Shared.Api;

namespace CommunicationApp.Tests.Api;

public sealed class ChatsTests : ApiTest
{
    public ChatsTests(PostgresFixture postgres) : base(postgres)
    {
        Factory.Senders.TelegramChats.AddRange(
        [
            new ProviderChat("1", "Olena", ChatKind.Private),
            new ProviderChat("2", "Family", ChatKind.Group),
            new ProviderChat("3", "News", ChatKind.Channel)
        ]);
    }

    [Fact]
    public async Task Get_Slack_DirectMessagesOnChannelsOff()
    {
        Factory.Senders.SlackChats.AddRange([new ProviderChat("D1", "Olena", ChatKind.Private), new ProviderChat("C1", "#general", ChatKind.Group)]);

        var chats = await Client.GetFromJsonAsync<List<ChatStatus>>("/providers/Slack/chats", TestContext.Current.CancellationToken);

        Assert.Equal([new ChatStatus("D1", "Olena", ChatKind.Private, true), new ChatStatus("C1", "#general", ChatKind.Group, false)], chats);
    }

    [Fact]
    public async Task Get_NothingSaved_ReturnsChatsWithDefaults()
    {
        var chats = await Get();

        Assert.Equal(
            new[]
            {
                new ChatStatus("1", "Olena", ChatKind.Private, true),
                new ChatStatus("2", "Family", ChatKind.Group, false),
                new ChatStatus("3", "News", ChatKind.Channel, false)
            },
            chats.ToArray());
    }

    [Fact]
    public async Task Get_ReturnsKindAsName()
    {
        var json = await Client.GetStringAsync("/providers/Telegram/chats", TestContext.Current.CancellationToken);

        Assert.Contains("\"kind\":\"Channel\"", json);
    }

    [Fact]
    public async Task Put_SwitchChannelOn_OnlyThatChatChanges()
    {
        await Put("3", true);

        Assert.Equal(new[] { true, false, true }, (await Get()).Select(x => x.Enabled).ToArray());
    }

    [Fact]
    public async Task Put_SwitchPrivateChatOff_ChatIsDisabled()
    {
        await Put("1", false);

        Assert.False((await Get()).Single(x => x.ChatId == "1").Enabled);
    }

    [Fact]
    public async Task Put_SwitchOnThenOff_ChatIsDisabled()
    {
        await Put("3", true);

        await Put("3", false);

        Assert.False((await Get()).Single(x => x.ChatId == "3").Enabled);
    }

    [Fact]
    public async Task Put_SwitchChannelOn_OtherUserKeepsDefault()
    {
        var otherUser = Factory.CreateClient().Authorized(Factory.Services, ApiFactory.OtherPhoneNumber);
        await Put("3", true);

        var chats = await otherUser.GetFromJsonAsync<List<ChatStatus>>("/providers/Telegram/chats", TestContext.Current.CancellationToken) ?? [];

        Assert.False(chats.Single(x => x.ChatId == "3").Enabled);
    }

    [Fact]
    public async Task Put_SwitchChannelOn_ItsMessagesArePublished()
    {
        await Put("3", true);

        await Factory.SendSms(new Message("Telegram|3|hello", "3", ChatKind.Channel));

        Assert.Equal(new[] { "Telegram|3|hello" }, Factory.Publisher.Published);
    }

    [Theory]
    [InlineData("Email")]
    [InlineData("Teams")]
    public async Task Get_ProviderWithoutChatSelection_ReturnsBadRequest(string target)
    {
        var response = await Client.GetAsync($"/providers/{target}/chats", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal($"Chats cannot be chosen for {target}", problem?.Detail);
    }

    [Fact]
    public async Task Put_ProviderWithoutChatSelection_ReturnsBadRequest()
    {
        var response = await Client.PutAsJsonAsync("/providers/Email/chats/C1", new ProviderSwitch(true), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Get_TelegramFails_ReturnsBadGatewayWithReason()
    {
        Factory.Senders.Exception = new InvalidOperationException("Telegram is not logged in");

        var response = await Client.GetAsync("/providers/Telegram/chats", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal("Telegram is not logged in", problem?.Detail);
    }

    private async Task<List<ChatStatus>> Get()
    {
        return await Client.GetFromJsonAsync<List<ChatStatus>>("/providers/Telegram/chats", TestContext.Current.CancellationToken) ?? [];
    }

    private async Task Put(string chatId, bool enabled)
    {
        var response = await Client.PutAsJsonAsync($"/providers/Telegram/chats/{chatId}", new ProviderSwitch(enabled), TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
    }
}
