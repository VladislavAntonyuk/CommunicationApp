using System.Net.Mail;
using CommunicationApi.Services.Email;
using CommunicationApi.Services.Slack;
using CommunicationApi.Services.Telegram;
using Mailjet.Client.Exceptions;
using Shared.Api;
using SlackNet;

namespace CommunicationApi.Services;

public sealed class IncomingSmsRouter(ITelegramService telegram, ISlackService slack, IEmailService email)
{
    private static readonly string[] TransientSlackErrors = ["internal_error", "service_unavailable", "request_timeout"];

    public async Task Send(string? text)
    {
        var (target, recipient, subject, message) = Parse(text);
        try
        {
            switch (target)
            {
                case Target.Telegram:
                    await telegram.Send(recipient, message);
                    break;
                case Target.Slack:
                    await slack.Send(recipient, message);
                    break;
                default:
                    await email.Send(recipient, subject!, message);
                    break;
            }
        }
        catch (Exception ex) when (ex is TelegramLoginException or ArgumentException or SlackLoginException or MailjetClientConfigurationException
                                   || ex is SlackException slackError && !TransientSlackErrors.Contains(slackError.ErrorCode)
                                   || ex is MailjetServerException { HttpCode: >= 400 and < 500 and not 429 })
        {
            throw new PermanentSendException(ex.Message, ex);
        }
    }

    private static (Target Target, string Recipient, string? Subject, string Text) Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            throw new PermanentSendException("Text is required");

        var targetName = text.Split('|', 2)[0].Trim();
        if (!Enum.GetNames<Target>().Contains(targetName, StringComparer.OrdinalIgnoreCase))
            throw new PermanentSendException($"Unknown target '{targetName}'");

        var target = Enum.Parse<Target>(targetName, true);
        if (target == Target.Teams)
            throw new PermanentSendException("Teams is not supported yet");

        if (target == Target.Email)
            return ParseEmail(text);

        var parts = text.Split('|', 3);
        if (parts.Length < 3)
            throw new PermanentSendException($"Expected {target}|recipient|text");

        if (target == Target.Telegram && !long.TryParse(parts[1], out _))
            throw new PermanentSendException("Telegram recipient must be a numeric chat id");

        if (target == Target.Slack && string.IsNullOrWhiteSpace(parts[1]))
            throw new PermanentSendException("Slack recipient must be a channel id");

        return (target, parts[1], null, parts[2]);
    }

    private static (Target Target, string Recipient, string? Subject, string Text) ParseEmail(string text)
    {
        var parts = text.Split('|', 4);
        if (parts.Length < 4)
            throw new PermanentSendException("Expected Email|to|subject|text");

        if (!MailAddress.TryCreate(parts[1].Trim(), out var address))
            throw new PermanentSendException("Email recipient must be an email address");

        return (Target.Email, address.Address, parts[2], parts[3]);
    }
}
