using System.Security.Cryptography;
using CommunicationApi.Database;
using CommunicationApi.Services.Auth;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Shared.Api;
using SlackNet;

namespace CommunicationApi.Services.Slack;

public sealed class SlackLoginService(
    CommunicationApiDbContext dbContext,
    ICurrentUser currentUser,
    ISlackAuthClient slack,
    IOptions<SlackSettings> settings,
    IConfiguration configuration,
    IDataProtectionProvider dataProtection,
    ILogger<SlackLoginService> logger)
{
    private static readonly TimeSpan StateLifetime = TimeSpan.FromMinutes(10);

    private static readonly string[] UserScopes =
    [
        "channels:history", "groups:history", "im:history", "mpim:history",
        "channels:read", "groups:read", "im:read", "mpim:read",
        "users:read", "chat:write"
    ];

    private readonly ITimeLimitedDataProtector _stateProtector = dataProtection.CreateProtector("Slack.OAuthState").ToTimeLimitedDataProtector();

    public async Task<SlackLoginStatus> GetStatus()
    {
        EnsureConfigured();

        return await dbContext.SlackLogins.AnyAsync(x => x.UserId == currentUser.RequiredId)
            ? new SlackLoginStatus(true)
            : new SlackLoginStatus(false, SignInUrl());
    }

    public async Task<SlackLoginStatus> Complete(string code, string state)
    {
        EnsureConfigured();

        string stateUserId;
        try
        {
            stateUserId = _stateProtector.Unprotect(state);
        }
        catch (CryptographicException)
        {
            throw new SlackLoginException("The Slack sign-in link is invalid or expired, start it again");
        }

        var userId = currentUser.RequiredId;
        if (stateUserId != userId.ToString())
            throw new SlackLoginException("This Slack sign-in was started by another account");

        SlackAccount account;
        try
        {
            account = await slack.Exchange(code);
        }
        catch (SlackException ex)
        {
            throw new SlackLoginException($"Slack refused the sign-in: {ex.ErrorCode}");
        }

        await dbContext.SlackLogins
            .Where(x => x.TeamId == account.TeamId && x.SlackUserId == account.UserId && x.UserId != userId)
            .ExecuteDeleteAsync();

        var login = await dbContext.SlackLogins.AsTracking().FirstOrDefaultAsync(x => x.UserId == userId);
        if (login == null)
        {
            dbContext.SlackLogins.Add(new SlackLogin
            {
                UserId = userId,
                TeamId = account.TeamId,
                SlackUserId = account.UserId,
                AccessToken = account.AccessToken,
                CreatedAt = DateTime.UtcNow
            });
        }
        else
        {
            login.TeamId = account.TeamId;
            login.SlackUserId = account.UserId;
            login.AccessToken = account.AccessToken;
            login.CreatedAt = DateTime.UtcNow;
        }

        await dbContext.SaveChangesAsync();
        return new SlackLoginStatus(true);
    }

    public async Task<SlackLoginStatus> Logout()
    {
        var login = await dbContext.SlackLogins.AsTracking().FirstOrDefaultAsync(x => x.UserId == currentUser.RequiredId);
        if (login != null)
        {
            try
            {
                await slack.Revoke(login.AccessToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Slack token of user {UserId} was not revoked", login.UserId);
            }

            dbContext.SlackLogins.Remove(login);
            await dbContext.SaveChangesAsync();
        }

        return await GetStatus();
    }

    private string SignInUrl() =>
        QueryHelpers.AddQueryString("https://slack.com/oauth/v2/authorize", new Dictionary<string, string?>
        {
            ["client_id"] = settings.Value.ClientId,
            ["user_scope"] = string.Join(',', UserScopes),
            ["redirect_uri"] = settings.Value.RedirectUrl,
            ["state"] = _stateProtector.Protect(currentUser.RequiredId.ToString(), StateLifetime)
        });

    private void EnsureConfigured()
    {
        if (!ReceivingProviders.IsConfigured(Target.Slack, configuration))
            throw new SlackLoginException("Slack is not set up on the server");
    }
}
