namespace CommunicationApi.Database;

public class SlackLogin
{
    public int UserId { get; set; }
    public required string TeamId { get; set; }
    public required string SlackUserId { get; set; }
    public required string AccessToken { get; set; }
    public DateTime CreatedAt { get; set; }
}
