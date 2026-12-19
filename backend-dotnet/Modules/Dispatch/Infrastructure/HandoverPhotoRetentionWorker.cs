using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Dispatch.Application;

namespace TailorFit.Modules.Dispatch.Infrastructure;

/// <summary>Runs <see cref="HandoverPhotoRetentionSweep"/> every HANDOVER_PHOTO_SWEEP_HOURS (default 24; 0 turns it off), first ten minutes after start-up.</summary>
internal sealed class HandoverPhotoRetentionWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<HandoverPhotoRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = config.GetValue("HANDOVER_PHOTO_SWEEP_HOURS", 24);
        if (hours <= 0) return;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(10), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(hours), clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var deleted = await scope.ServiceProvider.GetRequiredService<HandoverPhotoRetentionSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (deleted > 0) logger.LogInformation("Handover photo sweep deleted {Count} photos past retention.", deleted);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Handover photo sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
