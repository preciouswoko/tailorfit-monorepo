using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Riders.Application;

namespace TailorFit.Modules.Riders.Infrastructure.Presence;

/// <summary>Runs <see cref="RiderPresenceSweep"/> every RIDER_PRESENCE_SWEEP_SECONDS (default 30).</summary>
internal sealed class RiderPresenceWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<RiderPresenceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(Math.Clamp(config.GetValue("RIDER_PRESENCE_SWEEP_SECONDS", 30), 5, 120));
        try
        {
            using var timer = new PeriodicTimer(interval, clock);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var count = await scope.ServiceProvider.GetRequiredService<RiderPresenceSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (count > 0) logger.LogInformation("Took {Count} quiet riders offline.", count);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Rider presence sweep failed; will retry next run.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
