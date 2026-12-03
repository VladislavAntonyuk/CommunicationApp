using CommunicationApi.Services.Slack;

namespace CommunicationApp.Tests.Helpers;

public sealed class FakeSlackAuthClient : ISlackAuthClient
{
    public SlackAccount Account { get; set; } = new("T1", "U1", "xoxp-test");

    public Exception? RevokeException { get; set; }

    public List<string> Revoked { get; } = [];

    public Task<SlackAccount> Exchange(string code) => Task.FromResult(Account);

    public Task Revoke(string accessToken)
    {
        Revoked.Add(accessToken);
        return RevokeException == null ? Task.CompletedTask : Task.FromException(RevokeException);
    }
}
