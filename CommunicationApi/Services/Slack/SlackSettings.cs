namespace CommunicationApi.Services.Slack;

public class SlackSettings
{
    public required string ApiToken { get; set; }
    public required string ClientId { get; set; }
    public required string ClientSecret { get; set; }
    public required string RedirectUrl { get; set; }
    public required string AppCallbackUrl { get; set; }
    public bool UseSocketMode { get; set; }
    public string? AppLevelToken { get; set; }
    public string? SigningSecret { get; set; }
    public TimeSpan MaxMessageAge { get; set; }
}
