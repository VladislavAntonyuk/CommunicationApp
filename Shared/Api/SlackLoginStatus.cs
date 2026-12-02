namespace Shared.Api;

public record SlackLoginStatus(bool LoggedIn, string? SignInUrl = null);

public record SlackLoginCode(string Code, string State);
