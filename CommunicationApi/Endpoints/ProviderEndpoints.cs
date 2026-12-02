using CommunicationApi.Database;
using CommunicationApi.Services;
using CommunicationApi.Services.Auth;
using CommunicationApi.Services.Slack;
using CommunicationApi.Services.Telegram;
using Microsoft.EntityFrameworkCore;
using Shared.Api;

namespace CommunicationApi.Endpoints;

public static class ProviderEndpoints
{
    public static void MapProviders(this IEndpointRouteBuilder app)
    {
        app.MapGet("/providers",
            async (CommunicationApiDbContext dbContext, IConfiguration configuration) =>
            {
                var disabled = await dbContext.ProviderSettings
                    .Where(x => !x.Enabled)
                    .Select(x => x.Target)
                    .ToListAsync();

                return ReceivingProviders.All.Select(x =>
                    new ProviderStatus(x, !disabled.Contains(x), ReceivingProviders.IsConfigured(x, configuration)));
            }).WithDescription("Providers that can receive messages, and whether receiving is switched on for each.");

        app.MapPut("/providers/{target}",
            async (CommunicationApiDbContext dbContext, ICurrentUser currentUser, Target target, ProviderSwitch request) =>
            {
                if (!ReceivingProviders.All.Contains(target))
                    return Results.Problem($"{target} does not receive messages", statusCode: StatusCodes.Status400BadRequest);

                var setting = await dbContext.ProviderSettings.AsTracking().FirstOrDefaultAsync(x => x.Target == target);
                if (setting == null)
                    dbContext.ProviderSettings.Add(new ProviderSetting { UserId = currentUser.RequiredId, Target = target, Enabled = request.Enabled });
                else
                    setting.Enabled = request.Enabled;

                await dbContext.SaveChangesAsync();
                return Results.Ok();
            }).WithDescription("Switches receiving from a provider on or off.");

        app.MapGet("/providers/{target}/chats",
            async (CommunicationApiDbContext dbContext, ITelegramService telegramService, ISlackService slackService, ILogger<Program> logger, Target target) =>
            {
                if (!ReceivingProviders.All.Contains(target))
                    return Results.Problem($"Chats cannot be chosen for {target}", statusCode: StatusCodes.Status400BadRequest);

                try
                {
                    var chats = target == Target.Slack ? await slackService.GetChats() : await telegramService.GetChats();
                    var saved = await dbContext.ChatSettings
                        .Where(x => x.Target == target)
                        .ToDictionaryAsync(x => x.ChatId, x => x.Enabled);

                    return Results.Ok(chats.Select(x =>
                        new ChatStatus(x.Id, x.Title, x.Kind, saved.TryGetValue(x.Id, out var enabled) ? enabled : ChatDefaults.IsEnabled(x.Kind))));
                }
                catch (SlackLoginException ex)
                {
                    return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Failed to get {Target} chats", target);
                    return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
                }
            }).WithDescription("Chats of a provider, and whether messages from each are received.");

        app.MapPut("/providers/{target}/chats/{chatId}",
            async (CommunicationApiDbContext dbContext, ICurrentUser currentUser, Target target, string chatId, ProviderSwitch request) =>
            {
                if (!ReceivingProviders.All.Contains(target))
                    return Results.Problem($"Chats cannot be chosen for {target}", statusCode: StatusCodes.Status400BadRequest);

                var setting = await dbContext.ChatSettings.AsTracking().FirstOrDefaultAsync(x => x.Target == target && x.ChatId == chatId);
                if (setting == null)
                    dbContext.ChatSettings.Add(new ChatSetting { UserId = currentUser.RequiredId, Target = target, ChatId = chatId, Enabled = request.Enabled });
                else
                    setting.Enabled = request.Enabled;

                await dbContext.SaveChangesAsync();
                return Results.Ok();
            }).WithDescription("Switches receiving from one chat on or off.");
    }
}
