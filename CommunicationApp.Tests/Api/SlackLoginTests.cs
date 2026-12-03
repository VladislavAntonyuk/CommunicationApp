using System.Net;
using System.Net.Http.Json;
using CommunicationApi.Database;
using CommunicationApp.Tests.Helpers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Shared.Api;

namespace CommunicationApp.Tests.Api;

public sealed class SlackLoginTests(PostgresFixture postgres) : ApiTest(postgres)
{
    private HttpClient OtherClient => field ??= Factory.CreateClient().Authorized(Factory.Services, ApiFactory.OtherPhoneNumber);

    [Fact]
    public async Task Complete_OwnState_SavesLogin()
    {
        var response = await Complete(Client, await State(Client));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.Content.ReadFromJsonAsync<SlackLoginStatus>(TestContext.Current.CancellationToken))!.LoggedIn);
        var login = Assert.Single(Logins());
        Assert.Equal((TestTokens.SaveUser(Factory.Services).Id, "T1", "U1", "xoxp-test"), (login.UserId, login.TeamId, login.SlackUserId, login.AccessToken));
    }

    [Fact]
    public async Task Complete_StateOfAnotherUser_IsRejected()
    {
        var response = await Complete(Client, await State(OtherClient));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<ProblemDetails>(TestContext.Current.CancellationToken);
        Assert.Equal("This Slack sign-in was started by another account", problem?.Detail);
        Assert.Empty(Logins());
    }

    [Fact]
    public async Task Complete_SlackAccountOfAnotherUser_MovesItToThisUser()
    {
        (await Complete(OtherClient, await State(OtherClient))).EnsureSuccessStatusCode();

        (await Complete(Client, await State(Client))).EnsureSuccessStatusCode();

        var login = Assert.Single(Logins());
        Assert.Equal(TestTokens.SaveUser(Factory.Services).Id, login.UserId);
    }

    [Fact]
    public async Task Logout_RevokeFails_StillDisconnects()
    {
        (await Complete(Client, await State(Client))).EnsureSuccessStatusCode();
        Factory.SlackAuth.RevokeException = new HttpRequestException("Slack is down");

        var response = await Client.PostAsync("/slack/logout", null, TestContext.Current.CancellationToken);

        Assert.False((await response.Content.ReadFromJsonAsync<SlackLoginStatus>(TestContext.Current.CancellationToken))!.LoggedIn);
        Assert.Equal(["xoxp-test"], Factory.SlackAuth.Revoked);
        Assert.Empty(Logins());
    }

    [Theory]
    [InlineData("?code=c1&state=s1", "com.companyname.communicationclient://slack?code=c1&state=s1")]
    [InlineData("?error=access_denied", "com.companyname.communicationclient://slack?error=access_denied")]
    public async Task Callback_RedirectsToApp(string query, string location)
    {
        var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.GetAsync($"/slack/oauth/callback{query}", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(location, response.Headers.Location?.OriginalString);
    }

    private static async Task<string> State(HttpClient client)
    {
        var status = await client.GetFromJsonAsync<SlackLoginStatus>("/slack/login", TestContext.Current.CancellationToken);
        return QueryHelpers.ParseQuery(new Uri(status!.SignInUrl!).Query)["state"].ToString();
    }

    private static Task<HttpResponseMessage> Complete(HttpClient client, string state) =>
        client.PostAsJsonAsync("/slack/login", new SlackLoginCode("code", state), TestContext.Current.CancellationToken);

    private List<SlackLogin> Logins()
    {
        using var scope = Factory.Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<CommunicationApiDbContext>().SlackLogins.ToList();
    }
}
