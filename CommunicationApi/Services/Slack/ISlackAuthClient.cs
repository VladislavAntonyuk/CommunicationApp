namespace CommunicationApi.Services.Slack;

public interface ISlackAuthClient
{
    Task<SlackAccount> Exchange(string code);
    Task Revoke(string accessToken);
}

public record SlackAccount(string TeamId, string UserId, string AccessToken);
