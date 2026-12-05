using System.Text.RegularExpressions;
using TailorFit.Modules.Identity.Application;

namespace TailorFit.Modules.Identity.Infrastructure.Security;

/// <summary>
/// Reads the client's country from a header set by a trusted edge in front of the API, named by
/// GEOIP_COUNTRY_HEADER (for example CF-IPCountry when traffic comes through Cloudflare). With no header configured,
/// countries are unknown and the new-country check stays off. Never point this at a header clients can set directly.
/// </summary>
internal sealed partial class HeaderIpGeolocator(IHttpContextAccessor http, IConfiguration config) : IIpGeolocator
{
    public string? CurrentCountry()
    {
        var header = config["GEOIP_COUNTRY_HEADER"];
        if (string.IsNullOrWhiteSpace(header)) return null;

        var value = http.HttpContext?.Request.Headers[header].ToString().Trim().ToUpperInvariant();
        return value is not null && CountryCode().IsMatch(value) && value is not ("XX" or "T1") ? value : null;
    }

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryCode();
}

/// <summary>Runs <see cref="AccountSecuritySweep"/> every ACCOUNT_SWEEP_INTERVAL_HOURS (default 6), first after one minute.</summary>
internal sealed class AccountSecurityWorker(
    IServiceScopeFactory scopes,
    IConfiguration config,
    TimeProvider clock,
    ILogger<AccountSecurityWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hours = Math.Max(1, config.GetValue("ACCOUNT_SWEEP_INTERVAL_HOURS", 6));
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(1), clock, stoppingToken);
            using var timer = new PeriodicTimer(TimeSpan.FromHours(hours), clock);
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<AccountSecuritySweep>().RunAsync(clock.GetUtcNow(), stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Account security sweep failed; will retry next run.");
                }
            } while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
    }
}
