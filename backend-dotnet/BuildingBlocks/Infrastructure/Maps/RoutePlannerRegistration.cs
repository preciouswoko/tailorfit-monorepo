using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Maps;

public static class RoutePlannerRegistration
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Google when it has a key, otherwise the OSRM server in <c>OSRM_BASE_URL</c>. With neither, deliveries can't be
    /// priced and customers choose self-pickup.
    /// </summary>
    public static IServiceCollection AddRoutePlanner(this IServiceCollection services)
    {
        services.AddHttpClient(GoogleRoutePlanner.HttpClientName, c => c.Timeout = Timeout);
        services.AddHttpClient(OsrmRoutePlanner.HttpClientName, c => c.Timeout = Timeout);
        services.AddSingleton<GoogleRoutePlanner>();
        services.AddSingleton<OsrmRoutePlanner>();
        services.AddSingleton<IRoutePlanner>(sp =>
        {
            var google = sp.GetRequiredService<GoogleRoutePlanner>();
            return google.IsConfigured ? google : sp.GetRequiredService<OsrmRoutePlanner>();
        });
        return services;
    }
}
