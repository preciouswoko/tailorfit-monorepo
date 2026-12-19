using TailorFit.Modules.Identity.Application;

namespace TailorFit.Modules.Identity.Infrastructure;

/// <summary>
/// Runs <see cref="AccountDeletionSweep"/> every ACCOUNT_DELETION_SWEEP_HOURS (default 24; 0 turns it off), first ten
/// minutes after start-up.
/// </summary>
internal sealed class AccountDeletionWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<AccountDeletionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = config.GetValue("ACCOUNT_DELETION_SWEEP_HOURS", 24);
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
                    await scope.ServiceProvider.GetRequiredService<AccountDeletionSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Account deletion sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
