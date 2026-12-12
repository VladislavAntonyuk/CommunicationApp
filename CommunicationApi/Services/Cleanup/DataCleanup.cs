using CommunicationApi.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CommunicationApi.Services.Cleanup;

public class DataCleanup(CommunicationApiDbContext dbContext, IOptions<RetentionSettings> options, ILogger<DataCleanup> logger)
{
    public async Task Run(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;
        var now = DateTime.UtcNow;

        var incoming = await dbContext.IncomingMessages
            .Where(x => x.ReceivedAt < now - settings.IncomingMessages)
            .ExecuteDeleteAsync(cancellationToken);
        var outgoing = await dbContext.OutgoingMessages
            .Where(x => x.CreatedAt < now - settings.OutgoingMessages)
            .ExecuteDeleteAsync(cancellationToken);
        var loginCodes = await dbContext.LoginCodes
            .Where(x => x.CreatedAt < now - settings.LoginCodes)
            .ExecuteDeleteAsync(cancellationToken);

        if (incoming + outgoing + loginCodes > 0)
            logger.LogInformation("Deleted {Incoming} incoming messages, {Outgoing} outgoing messages and {LoginCodes} login codes",
                incoming, outgoing, loginCodes);
    }
}
