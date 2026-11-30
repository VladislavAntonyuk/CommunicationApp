using CommunicationApi.Services.Telegram;
using Shared.Api;

namespace CommunicationApi.Endpoints;

public static class TelegramEndpoints
{
    public static void MapTelegramLogin(this IEndpointRouteBuilder app)
    {
        app.MapGet("/telegram/login", (ITelegramLogin login, ILogger<Program> logger) => TelegramLoginResult(login.GetStatus, logger))
            .WithDescription("What is needed next to log in to Telegram: the phone, the code, the password, or nothing.");

        app.MapPost("/telegram/login", (ITelegramLogin login, ILogger<Program> logger, TelegramLoginValue request) =>
                string.IsNullOrWhiteSpace(request.Value)
                    ? Task.FromResult(Results.Problem("Value is required", statusCode: StatusCodes.Status400BadRequest))
                    : TelegramLoginResult(() => login.Submit(request.Value), logger))
            .WithDescription("Takes the value the login is waiting for and returns what is needed next.");

        app.MapPost("/telegram/logout", (ITelegramLogin login, ILogger<Program> logger) => TelegramLoginResult(login.Logout, logger))
            .WithDescription("Logs out of Telegram, or abandons a login that is waiting for a code or password.");
    }

    private static async Task<IResult> TelegramLoginResult(Func<Task<TelegramLoginStatus>> action, ILogger logger)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (TelegramLoginException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Telegram login request failed");
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
