using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Payments.Application;

namespace TailorFit.Modules.Payments.Infrastructure;

/// <summary>Runs <see cref="PayoutSweep"/> every PAYOUT_SWEEP_SECONDS (default 60; 0 turns it off, as the tests do).</summary>
internal sealed class PayoutWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<PayoutWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = config.GetValue("PAYOUT_SWEEP_SECONDS", 60);
        if (seconds <= 0) return;

        try
        {
            using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(seconds, 10, 3600)), clock);
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<PayoutSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Payout sweep failed; will retry next run.");
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
