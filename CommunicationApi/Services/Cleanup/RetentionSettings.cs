namespace CommunicationApi.Services.Cleanup;

public class RetentionSettings
{
    public required TimeSpan Interval { get; set; }

    public required TimeSpan IncomingMessages { get; set; }

    public required TimeSpan OutgoingMessages { get; set; }

    public required TimeSpan LoginCodes { get; set; }
}
