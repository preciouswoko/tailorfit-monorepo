using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Orders.Application;

namespace TailorFit.Modules.Orders.Infrastructure;

/// <summary>Runs <see cref="LateOrderSweep"/> every hour, first five minutes after start-up.</summary>
internal sealed class LateOrderWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<LateOrderWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), clock, stoppingToken);
            using var timer = new PeriodicTimer(Interval, clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var marked = await scope.ServiceProvider.GetRequiredService<LateOrderSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (marked > 0) logger.LogInformation("Late order sweep marked {Count} orders late.", marked);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Late order sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
