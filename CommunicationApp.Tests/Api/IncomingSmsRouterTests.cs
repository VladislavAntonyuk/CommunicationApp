using CommunicationApi.Services;
using CommunicationApi.Services.Slack;
using CommunicationApi.Services.Telegram;
using CommunicationApp.Tests.Helpers;
using Mailjet.Client.Exceptions;
using Shared.Api;
using SlackNet;
using SlackNet.WebApi;

namespace CommunicationApp.Tests.Api;

public sealed class IncomingSmsRouterTests
{
    private readonly FakeSenders _senders = new();

    private IncomingSmsRouter Router => new(_senders, _senders, _senders);

    [Theory]
    [InlineData("Telegram|123|hello", "hello")]
    [InlineData("telegram|123|hello", "hello")]
    [InlineData(" Telegram |123|hello", "hello")]
    [InlineData("Telegram|123|one|two|three", "one|two|three")]
    public async Task Send_PassesRecipientAndTextToTelegram(string text, string sentText)
    {
        await Router.Send(text);

        Assert.Equal([new SentMessage(Target.Telegram, "123", null, sentText)], _senders.Sent);
    }

    [Theory]
    [InlineData("", "Text is required")]
    [InlineData("   ", "Text is required")]
    [InlineData("hello", "Unknown target 'hello'")]
    [InlineData("Viber|123|hello", "Unknown target 'Viber'")]
    [InlineData("3|general|hello", "Unknown target '3'")]
    [InlineData("Teams|19:abc@thread.v2|hello", "Teams is not supported yet")]
    [InlineData("Telegram|123", "Expected Telegram|recipient|text")]
    [InlineData("Telegram|someone|hello", "Telegram recipient must be a numeric chat id")]
    [InlineData("Telegram||hello", "Telegram recipient must be a numeric chat id")]
    public async Task Send_InvalidText_IsPermanentAndSendsNothing(string text, string expectedMessage)
    {
        var exception = await Assert.ThrowsAsync<PermanentSendException>(() => Router.Send(text));

        Assert.Equal(expectedMessage, exception.Message);
        Assert.Equal(0, _senders.Attempts);
    }

    public static TheoryData<Exception> PermanentErrors =>
    [
        new TelegramLoginException("Telegram is not logged in"),
        new ArgumentException("Telegram chat 123 not found")
    ];

    [Theory]
    [MemberData(nameof(PermanentErrors))]
    public async Task Send_KnownPermanentError_IsPermanent(Exception error)
    {
        _senders.Exception = error;

        var exception = await Assert.ThrowsAsync<PermanentSendException>(() => Router.Send("Telegram|123|hello"));

        Assert.Same(error, exception.InnerException);
    }

    [Fact]
    public async Task Send_Slack_PassesChannelAndTextToSlack()
    {
        await Router.Send("Slack|C1|hello");

        Assert.Equal([new SentMessage(Target.Slack, "C1", null, "hello")], _senders.Sent);
    }

    [Theory]
    [InlineData("channel_not_found", true)]
    [InlineData("token_revoked", true)]
    [InlineData("internal_error", false)]
    public async Task Send_SlackError_IsPermanentUnlessTemporary(string error, bool permanent)
    {
        _senders.Exception = new SlackException(new ErrorResponse { Error = error });

        var exception = await Record.ExceptionAsync(() => Router.Send("Slack|C1|hello"));

        Assert.IsType(permanent ? typeof(PermanentSendException) : typeof(SlackException), exception);
    }

    [Fact]
    public async Task Send_SlackNotConnected_IsPermanent()
    {
        _senders.Exception = new SlackLoginException("Slack is not connected");

        await Assert.ThrowsAsync<PermanentSendException>(() => Router.Send("Slack|C1|hello"));
    }

    [Theory]
    [InlineData("Email|a@b.c|Hi|hello", "a@b.c", "Hi", "hello")]
    [InlineData("email| a@b.c |Hi|one|two", "a@b.c", "Hi", "one|two")]
    [InlineData("Email|Ann <a@b.c>|Hi|hello", "a@b.c", "Hi", "hello")]
    public async Task Send_Email_PassesAddressSubjectAndTextToEmail(string text, string recipient, string subject, string sentText)
    {
        await Router.Send(text);

        Assert.Equal([new SentMessage(Target.Email, recipient, subject, sentText)], _senders.Sent);
    }

    [Theory]
    [InlineData("Email|a@b.c|hello", "Expected Email|to|subject|text")]
    [InlineData("Email|someone|Hi|hello", "Email recipient must be an email address")]
    [InlineData("Email||Hi|hello", "Email recipient must be an email address")]
    public async Task Send_InvalidEmailText_IsPermanentAndSendsNothing(string text, string expectedMessage)
    {
        var exception = await Assert.ThrowsAsync<PermanentSendException>(() => Router.Send(text));

        Assert.Equal(expectedMessage, exception.Message);
        Assert.Equal(0, _senders.Attempts);
    }

    [Theory]
    [InlineData(400, true)]
    [InlineData(401, true)]
    [InlineData(403, true)]
    [InlineData(429, false)]
    [InlineData(500, false)]
    public async Task Send_MailjetError_IsPermanentUnlessTemporary(int httpCode, bool permanent)
    {
        _senders.Exception = new MailjetServerException("Mailjet error") { HttpCode = httpCode };

        var exception = await Record.ExceptionAsync(() => Router.Send("Email|a@b.c|Hi|hello"));

        Assert.IsType(permanent ? typeof(PermanentSendException) : typeof(MailjetServerException), exception);
    }

    [Fact]
    public async Task Send_MailjetConfigurationError_IsPermanent()
    {
        _senders.Exception = new MailjetClientConfigurationException("Valid email address is required");

        await Assert.ThrowsAsync<PermanentSendException>(() => Router.Send("Email|a@b.c|Hi|hello"));
    }

    [Fact]
    public async Task Send_OtherError_IsPassedThrough()
    {
        _senders.Exception = new InvalidOperationException("Network is down");

        await Assert.ThrowsAsync<InvalidOperationException>(() => Router.Send("Telegram|123|hello"));
    }
}
