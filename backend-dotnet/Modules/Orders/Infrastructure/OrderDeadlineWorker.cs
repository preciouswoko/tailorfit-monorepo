using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Orders.Application;

namespace TailorFit.Modules.Orders.Infrastructure;

/// <summary>
/// Runs <see cref="LateOrderSweep"/>, <see cref="StalledOrderSweep"/> and <see cref="FabricReturnSweep"/> every hour, first
/// five minutes after start-up. One failing doesn't stop the others.
/// </summary>
internal sealed class OrderDeadlineWorker(IServiceScopeFactory scopes, TimeProvider clock, ILogger<OrderDeadlineWorker> logger) : BackgroundService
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
                await RunAsync<LateOrderSweep>("late orders", (s, now) => s.RunAsync(now, stoppingToken));
                await RunAsync<StalledOrderSweep>("stalled orders", (s, now) => s.RunAsync(now, stoppingToken));
                await RunAsync<FabricReturnSweep>("fabric returns", (s, now) => s.RunAsync(now, stoppingToken));
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }

    private async Task RunAsync<TSweep>(string name, Func<TSweep, DateTimeOffset, Task<int>> run) where TSweep : notnull
    {
        try
        {
            using var scope = scopes.CreateScope();
            var count = await run(scope.ServiceProvider.GetRequiredService<TSweep>(), clock.GetUtcNow());
            if (count > 0) logger.LogInformation("The hourly check of {Sweep} acted on {Count} orders.", name, count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "The hourly check of {Sweep} failed; will retry next run.", name);
        }
    }
}
