namespace CommunicationApi.Database;

public class OutgoingMessage
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool? Sent { get; set; }
    public string? Error { get; set; }
}
