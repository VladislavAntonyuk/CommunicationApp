using CommunicationApi.Database;
using CommunicationApi.Services.Auth;
using Microsoft.AspNetCore.Authentication.BearerToken;
using Microsoft.Extensions.Options;
using Shared.Api;

namespace CommunicationApi.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuth(this IEndpointRouteBuilder app)
    {
        app.MapPost("/auth/code", async (LoginCodeService codes, HttpResponse response, LoginPhone request) =>
            {
                switch (await codes.SendCode(request.PhoneNumber))
                {
                    case SendCodeResult.Sent sent:
                        return Results.Ok(new LoginPhone(sent.PhoneNumber));
                    case SendCodeResult.TooSoon tooSoon:
                        response.Headers.RetryAfter = ((int)Math.Ceiling(tooSoon.RetryAfter.TotalSeconds)).ToString();
                        return Results.Problem("Too many codes requested, try again later", statusCode: StatusCodes.Status429TooManyRequests);
                    default:
                        return Results.Problem("Invalid phone number", statusCode: StatusCodes.Status400BadRequest);
                }
            }).WithDescription("Sends a login code by SMS to the phone number.");

        app.MapPost("/auth/login", async (LoginCodeService codes, LoginRequest request) =>
                await codes.CheckCode(request.PhoneNumber, request.Code) switch
                {
                    CheckCodeResult.Valid valid => Results.SignIn(UserPrincipal.Create(valid.User), authenticationScheme: BearerTokenDefaults.AuthenticationScheme),
                    CheckCodeResult.TooManyAttempts => Results.Problem("Too many wrong codes, request a new one", statusCode: StatusCodes.Status429TooManyRequests),
                    CheckCodeResult.Invalid invalid => Results.Problem(invalid.Reason, statusCode: StatusCodes.Status400BadRequest),
                    _ => throw new InvalidOperationException()
                })
            .WithDescription("Checks the login code and returns access and refresh tokens.");

        app.MapPost("/auth/refresh", async (IOptionsMonitor<BearerTokenOptions> bearerOptions, CommunicationApiDbContext dbContext, RefreshRequest request) =>
            {
                var ticket = bearerOptions.Get(BearerTokenDefaults.AuthenticationScheme).RefreshTokenProtector.Unprotect(request.RefreshToken);
                if (ticket?.Properties.ExpiresUtc is not { } expiresUtc || DateTimeOffset.UtcNow >= expiresUtc || UserPrincipal.UserId(ticket.Principal) is not { } userId)
                    return Results.Challenge();

                var user = await dbContext.Users.FindAsync(userId);
                return user == null
                    ? Results.Challenge()
                    : Results.SignIn(UserPrincipal.Create(user), authenticationScheme: BearerTokenDefaults.AuthenticationScheme);
            })
            .WithDescription("Exchanges a refresh token for new access and refresh tokens.");
    }
}
