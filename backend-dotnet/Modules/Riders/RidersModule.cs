using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Infrastructure.Locations;
using TailorFit.Modules.Riders.Infrastructure.Persistence;
using TailorFit.Modules.Riders.Infrastructure.Presence;

namespace TailorFit.Modules.Riders;

/// <summary>Rider profiles, KYC, online state and the Redis GEO index dispatch uses to find the nearest rider.</summary>
public static class RidersModule
{
    public static IServiceCollection AddRidersModule(this IServiceCollection services, IConfiguration configuration)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IRiderProfileRepository, RiderProfileRepository>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, RiderAccountErasure>();
        services.AddScoped<IRiderDirectory, RiderDirectory>();
        services.AddScoped<RiderMapper>();

        services.AddScoped<GetMyRiderProfile>();
        services.AddScoped<SaveMyRiderProfile>();
        services.AddScoped<RequestRiderDocumentUpload>();
        services.AddScoped<RemoveRiderDocument>();
        services.AddScoped<SubmitRiderForVerification>();
        services.AddScoped<GoOnline>();
        services.AddScoped<GoOffline>();
        services.AddScoped<PingRiderLocation>();
        services.AddScoped<ListAvailableRiders>();
        services.AddScoped<ListRidersForReview>();
        services.AddScoped<GetRiderForReview>();
        services.AddScoped<VerifyRider>();
        services.AddScoped<RejectRider>();
        services.AddScoped<RiderPresenceSweep>();
        services.AddHostedService<RiderPresenceWorker>();

        AddRiderLocations(services, configuration);
        return services;
    }

    private static void AddRiderLocations(IServiceCollection services, IConfiguration configuration)
    {
        var redisUrl = configuration["REDIS_URL"] ?? configuration.GetConnectionString("Redis");
        if (string.IsNullOrWhiteSpace(redisUrl))
        {
            services.AddSingleton<IRiderLocations, UnavailableRiderLocations>();
            return;
        }

        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var options = ConfigurationOptions.Parse(redisUrl);
            options.AbortOnConnectFail = false;
            return ConnectionMultiplexer.Connect(options);
        });
        services.AddSingleton<IRiderLocations, RedisRiderLocations>();
    }
}
