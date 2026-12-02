using Microsoft.Extensions.Options;
using SlackNet;

namespace CommunicationApi.Services.Slack;

public class SlackAuthClient(IOptions<SlackSettings> settings) : ISlackAuthClient
{
    private readonly ISlackApiClient _client = new SlackServiceBuilder().GetApiClient();

    public async Task<SlackAccount> Exchange(string code)
    {
        var response = await _client.OAuthV2.Access(
            clientId: settings.Value.ClientId,
            clientSecret: settings.Value.ClientSecret,
            code: code,
            grantType: null,
            redirectUrl: settings.Value.RedirectUrl,
            refreshToken: null,
            codeVerifier: null);

        if (response.Team?.Id is not { } teamId || response.AuthedUser?.Id is not { } userId || response.AuthedUser.AccessToken is not { } accessToken)
            throw new SlackLoginException("Slack did not return a user token");

        return new SlackAccount(teamId, userId, accessToken);
    }

    public Task Revoke(string accessToken) => _client.WithAccessToken(accessToken).Auth.Revoke(false, CancellationToken.None);
}
