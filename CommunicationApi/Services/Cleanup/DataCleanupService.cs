using Microsoft.Extensions.Options;

namespace CommunicationApi.Services.Cleanup;

public class DataCleanupService(IServiceScopeFactory scopeFactory, IOptions<RetentionSettings> options, ILogger<DataCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.Interval);
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<DataCleanup>().Run(stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Could not delete old data");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
