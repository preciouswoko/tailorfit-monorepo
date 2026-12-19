using TailorFit.Modules.Measurement.Application;

namespace TailorFit.Modules.Measurement.Infrastructure;

/// <summary>
/// Runs <see cref="StaleScanSweep"/> and then <see cref="ScanPhotoRetentionSweep"/> every five minutes, first one minute
/// after start-up, so a scan the stale sweep fails loses its photos in the same run.
/// </summary>
internal sealed class StaleScanWorker(
    IServiceScopeFactory scopes,
    TimeProvider clock,
    ILogger<StaleScanWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            using var timer = new PeriodicTimer(Interval, clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var expired = await scope.ServiceProvider.GetRequiredService<StaleScanSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (expired > 0) logger.LogInformation("Stale scan sweep failed {Count} scans and released their slots.", expired);
                    var cleared = await scope.ServiceProvider.GetRequiredService<ScanPhotoRetentionSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (cleared > 0) logger.LogInformation("Scan photo sweep deleted the photos of {Count} finished scans.", cleared);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Stale scan sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
