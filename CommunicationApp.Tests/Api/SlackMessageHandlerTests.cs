using CommunicationApi.Database;
using CommunicationApi.Services.Slack;
using CommunicationApp.Tests.Helpers;
using Microsoft.Extensions.DependencyInjection;
using Shared.Api;
using SlackNet;
using SlackNet.Events;
using Message = Shared.Api.Message;
using User = CommunicationApi.Database.User;

namespace CommunicationApp.Tests.Api;

public sealed class SlackMessageHandlerTests(PostgresFixture postgres) : ApiTest(postgres)
{
    private static readonly DateTime Now = new(2026, 12, 2, 9, 0, 0, DateTimeKind.Utc);
    private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

    [Fact]
    public async Task Handle_MessageFromSomeoneElse_IsSentToConnectedUser()
    {
        var user = Connect("U1");

        await Handle(Callback(sender: "U2", authorizedUser: "U1"));

        var sms = Assert.Single(Factory.Publisher.Sms);
        Assert.Equal(("Slack|D1|hello", user.PhoneNumber), (sms.Text, sms.To));
    }

    [Fact]
    public async Task Handle_OwnMessage_IsSkipped()
    {
        Connect("U1");

        await Handle(Callback(sender: "U1", authorizedUser: "U1"));

        Assert.Empty(Factory.Publisher.Sms);
    }

    [Theory]
    [InlineData("im", ChatKind.Private)]
    [InlineData("mpim", ChatKind.Group)]
    [InlineData("channel", ChatKind.Group)]
    [InlineData("group", ChatKind.Group)]
    public void ToSms_KindFromChannelType(string channelType, ChatKind kind)
    {
        var sms = SlackMessageHandler.ToSms(Callback(channelType: channelType, at: Now), Now, MaxAge);

        Assert.Equal(new Message("Slack|D1|hello", "D1", kind), sms);
    }

    [Theory]
    [InlineData("message_changed", null, 0)]
    [InlineData(null, "B1", 0)]
    [InlineData(null, null, 6)]
    public void ToSms_EditBotOrOld_IsSkipped(string? subtype, string? botId, int minutesAgo)
    {
        var callback = Callback(subtype: subtype, botId: botId, at: Now.AddMinutes(-minutesAgo));

        Assert.Null(SlackMessageHandler.ToSms(callback, Now, MaxAge));
    }

    [Fact]
    public void Escape_ControlCharacters_AreEscaped()
    {
        Assert.Equal("a &amp; &lt;!channel&gt;", SlackService.Escape("a & <!channel>"));
    }

    private User Connect(string slackUserId)
    {
        var user = TestTokens.SaveUser(Factory.Services);
        using var scope = Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<CommunicationApiDbContext>();
        dbContext.SlackLogins.Add(new SlackLogin { UserId = user.Id, TeamId = "T1", SlackUserId = slackUserId, AccessToken = "xoxp-test" });
        dbContext.SaveChanges();
        return user;
    }

    private async Task Handle(EventCallback callback)
    {
        await using var scope = Factory.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SlackMessageHandler>().Handle(callback);
    }

    private static EventCallback Callback(
        string sender = "U2",
        string authorizedUser = "U1",
        string channelType = "im",
        string? subtype = null,
        string? botId = null,
        DateTime? at = null) =>
        new()
        {
            TeamId = "T1",
            EventTime = (int)new DateTimeOffset(at ?? DateTime.UtcNow).ToUnixTimeSeconds(),
            Authorizations = [new Authorization { TeamId = "T1", UserId = authorizedUser }],
            Event = new MessageEvent
            {
                User = sender,
                Channel = "D1",
                ChannelType = channelType,
                Text = "hello",
                Subtype = subtype!,
                BotId = botId!
            }
        };
}
