using TailorFit.Modules.Measurement.Application;

namespace TailorFit.Modules.Measurement.Infrastructure;

/// <summary>Runs <see cref="MeasurementReminderSweep"/> every MEASUREMENT_REMINDER_SWEEP_HOURS (default 12), first after two minutes.</summary>
internal sealed class MeasurementReminderWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<MeasurementReminderWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = Math.Max(1, config.GetValue("MEASUREMENT_REMINDER_SWEEP_HOURS", 12));
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(hours), clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<MeasurementReminderSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Measurement reminder sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
