using CommunicationApi.Database;
using CommunicationApi.Services.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shared.Api;
using SlackNet;
using SlackNet.Events;

namespace CommunicationApi.Services.Slack;

public sealed class SlackMessageHandler(
    CommunicationApiDbContext dbContext,
    IServiceScopeFactory scopeFactory,
    IOptions<SlackSettings> settings,
    ILogger<SlackMessageHandler> logger) : IEventHandler
{
    public async Task Handle(EventCallback callback)
    {
        if (ToSms(callback, DateTime.UtcNow, settings.Value.MaxMessageAge) is not { } sms)
            return;

        var sender = ((MessageEvent)callback.Event).User;
        foreach (var authorization in callback.Authorizations.Where(x => !x.IsBot && x.UserId != sender))
        {
            var teamId = authorization.TeamId ?? callback.TeamId;
            var userId = await dbContext.SlackLogins
                .Where(x => x.TeamId == teamId && x.SlackUserId == authorization.UserId)
                .Select(x => (int?)x.UserId)
                .FirstOrDefaultAsync();
            if (userId == null)
                continue;

            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                scope.ServiceProvider.GetRequiredService<ICurrentUser>().Set(userId.Value);
                await scope.ServiceProvider.GetRequiredService<OutgoingSmsSender>().Send(Target.Slack, sms);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Slack message for user {UserId} was not forwarded", userId);
            }
        }
    }

    public static Shared.Api.Message? ToSms(EventCallback callback, DateTime now, TimeSpan maxAge)
    {
        if (callback.Event is not MessageEvent message || message.Subtype != null || message.BotId != null)
            return null;

        if (string.IsNullOrEmpty(message.Channel) || string.IsNullOrEmpty(message.Text))
            return null;

        if (now - callback.EventDateTime > maxAge)
            return null;

        var kind = message.ChannelType == "im" ? ChatKind.Private : ChatKind.Group;
        return new Shared.Api.Message($"Slack|{message.Channel}|{message.Text}", message.Channel, kind);
    }
}
