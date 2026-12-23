using TailorFit.Modules.Audit.Application;

namespace TailorFit.Modules.Audit.Infrastructure;

/// <summary>Runs <see cref="ErrorLogRetentionSweep"/> once a day, first five minutes after start-up.</summary>
internal sealed class ErrorLogRetentionWorker(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<ErrorLogRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromDays(1), clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var deleted = await scope.ServiceProvider.GetRequiredService<ErrorLogRetentionSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (deleted > 0) logger.LogInformation("Error log sweep deleted {Count} old entries.", deleted);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Error log sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
