using TailorFit.Modules.DesignIdeas.Application;

namespace TailorFit.Modules.DesignIdeas.Infrastructure;

/// <summary>Runs <see cref="DesignIdeaRetentionSweep"/> every DESIGN_IDEA_SWEEP_MINUTES (default 60; 0 turns it off), first five minutes after start-up.</summary>
internal sealed class DesignIdeaRetentionWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<DesignIdeaRetentionWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var minutes = config.GetValue("DESIGN_IDEA_SWEEP_MINUTES", 60);
        if (minutes <= 0) return;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(5), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes), clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var deleted = await scope.ServiceProvider.GetRequiredService<DesignIdeaRetentionSweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                    if (deleted > 0) logger.LogInformation("Design idea retention sweep deleted {Count} unused ideas and their photos.", deleted);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Design idea retention sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
