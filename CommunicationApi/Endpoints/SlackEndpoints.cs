using CommunicationApi.Services.Slack;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using Shared.Api;

namespace CommunicationApi.Endpoints;

public static class SlackEndpoints
{
    public static void MapSlackCallback(this IEndpointRouteBuilder app)
    {
        app.MapGet("/slack/oauth/callback", (IOptions<SlackSettings> settings, string? code, string? state, string? error) =>
            {
                if (error != null)
                    return Results.Redirect(QueryHelpers.AddQueryString(settings.Value.AppCallbackUrl, "error", error));

                if (string.IsNullOrEmpty(code) || string.IsNullOrEmpty(state))
                    return Results.Problem("Code and state are required", statusCode: StatusCodes.Status400BadRequest);

                return Results.Redirect(QueryHelpers.AddQueryString(settings.Value.AppCallbackUrl, new Dictionary<string, string?>
                {
                    ["code"] = code,
                    ["state"] = state
                }));
            })
            .WithDescription("Where Slack returns after sign-in. Passes the result on to the app, which completes the sign-in.");
    }

    public static void MapSlackLogin(this IEndpointRouteBuilder app)
    {
        app.MapGet("/slack/login", (SlackLoginService login, ILogger<Program> logger) => SlackLoginResult(login.GetStatus, logger))
            .WithDescription("Whether Slack is connected, and the sign-in link if it is not.");

        app.MapPost("/slack/login", (SlackLoginService login, ILogger<Program> logger, SlackLoginCode request) =>
                string.IsNullOrWhiteSpace(request.Code) || string.IsNullOrWhiteSpace(request.State)
                    ? Task.FromResult(Results.Problem("Code and state are required", statusCode: StatusCodes.Status400BadRequest))
                    : SlackLoginResult(() => login.Complete(request.Code, request.State), logger))
            .WithDescription("Completes the Slack sign-in with the code and state Slack returned to the app.");

        app.MapPost("/slack/logout", (SlackLoginService login, ILogger<Program> logger) => SlackLoginResult(login.Logout, logger))
            .WithDescription("Disconnects Slack and revokes its token.");
    }

    private static async Task<IResult> SlackLoginResult(Func<Task<SlackLoginStatus>> action, ILogger logger)
    {
        try
        {
            return Results.Ok(await action());
        }
        catch (SlackLoginException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Slack login request failed");
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
