using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Dispatch.Application;

namespace TailorFit.Modules.Dispatch.Infrastructure;

/// <summary>Runs <see cref="DispatchSweep"/> every DISPATCH_SWEEP_SECONDS (default 5; 0 turns it off, as the tests do).</summary>
internal sealed class DispatchWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<DispatchWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = config.GetValue("DISPATCH_SWEEP_SECONDS", 5);
        if (seconds <= 0) return;

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Min(seconds, 30)), clock);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<DispatchSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Dispatch sweep failed; will retry next run.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
