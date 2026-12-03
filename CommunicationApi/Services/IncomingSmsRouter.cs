using CommunicationApi.Services.Slack;
using CommunicationApi.Services.Telegram;
using Shared.Api;
using SlackNet;

namespace CommunicationApi.Services;

public sealed class IncomingSmsRouter(ITelegramService telegram, ISlackService slack)
{
    private static readonly string[] TransientSlackErrors = ["internal_error", "service_unavailable", "request_timeout"];

    public async Task Send(string? text)
    {
        var (target, recipient, message) = Parse(text);
        try
        {
            if (target == Target.Telegram)
                await telegram.Send(recipient, message);
            else
                await slack.Send(recipient, message);
        }
        catch (Exception ex) when (ex is TelegramLoginException or ArgumentException or SlackLoginException
                                   || ex is SlackException slackError && !TransientSlackErrors.Contains(slackError.ErrorCode))
        {
            throw new PermanentSendException(ex.Message, ex);
        }
    }

    private static (Target Target, string Recipient, string Text) Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new PermanentSendException("Text is required");

        var targetName = text.Split('|', 2)[0].Trim();
        if (!Enum.GetNames<Target>().Contains(targetName, StringComparer.OrdinalIgnoreCase))
            throw new PermanentSendException($"Unknown target '{targetName}'");

        var target = Enum.Parse<Target>(targetName, true);
        if (target is not (Target.Telegram or Target.Slack))
            throw new PermanentSendException("Only Telegram and Slack are supported for now");

        var parts = text.Split('|', 3);
        if (parts.Length < 3)
            throw new PermanentSendException($"Expected {target}|recipient|text");

        if (target == Target.Telegram && !long.TryParse(parts[1], out _))
            throw new PermanentSendException("Telegram recipient must be a numeric chat id");

        if (target == Target.Slack && string.IsNullOrWhiteSpace(parts[1]))
            throw new PermanentSendException("Slack recipient must be a channel id");

        return (target, parts[1], parts[2]);
    }
}
