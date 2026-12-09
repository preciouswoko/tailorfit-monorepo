using StackExchange.Redis;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Riders.Infrastructure.Locations;

/// <summary>
/// Rider positions in one Redis GEO set. A member only exists in the set while the rider is online: going offline
/// removes it, so a nearest search can never return an offline rider.
/// </summary>
internal sealed class RedisRiderLocations(IConnectionMultiplexer redis) : IRiderLocations
{
    private const string LocationKey = "tailorfit:riders:locations";

    public bool IsAvailable => true;

    public async Task UpdateAsync(string riderId, double latitude, double longitude, CancellationToken ct = default)
    {
        try
        {
            await redis.GetDatabase().GeoAddAsync(LocationKey, new GeoEntry(longitude, latitude, riderId));
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException)
        {
            throw new RiderLocationUnavailableException("Rider location storage is unavailable.", ex);
        }
    }

    public async Task RemoveAsync(string riderId, CancellationToken ct = default)
    {
        try
        {
            await redis.GetDatabase().GeoRemoveAsync(LocationKey, riderId);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException)
        {
            throw new RiderLocationUnavailableException("Rider location storage is unavailable.", ex);
        }
    }

    public async Task<GeoPoint?> FindAsync(string riderId, CancellationToken ct = default)
    {
        try
        {
            var position = await redis.GetDatabase().GeoPositionAsync(LocationKey, riderId);
            return position is { } p ? new GeoPoint(p.Latitude, p.Longitude) : null;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException)
        {
            throw new RiderLocationUnavailableException("Rider location storage is unavailable.", ex);
        }
    }

    public async Task<IReadOnlyList<NearbyRider>> NearestOnlineAsync(
        double latitude, double longitude, double radiusKm, int limit, CancellationToken ct = default)
    {
        try
        {
            var results = await redis.GetDatabase().GeoSearchAsync(
                key: LocationKey,
                longitude: longitude,
                latitude: latitude,
                shape: new GeoSearchCircle(radiusKm, GeoUnit.Kilometers),
                count: Math.Max(limit, 1),
                demandClosest: true,
                order: Order.Ascending,
                options: GeoRadiusOptions.WithDistance | GeoRadiusOptions.WithCoordinates);

            return results
                .Where(r => r.Position is not null && r.Distance is not null)
                .OrderBy(r => r.Distance)
                .Take(Math.Max(limit, 1))
                .Select(r => new NearbyRider(
                    r.Member.ToString(),
                    r.Position!.Value.Latitude,
                    r.Position.Value.Longitude,
                    r.Distance!.Value))
                .ToList();
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or ObjectDisposedException)
        {
            throw new RiderLocationUnavailableException("Rider location storage is unavailable.", ex);
        }
    }
}

/// <summary>Used when REDIS_URL is not configured. A ping or dispatch attempt answers 503 instead of silently failing.</summary>
internal sealed class UnavailableRiderLocations : IRiderLocations
{
    public bool IsAvailable => false;

    public Task UpdateAsync(string riderId, double latitude, double longitude, CancellationToken ct = default) =>
        throw new RiderLocationUnavailableException("Rider location storage is not configured.");

    public Task RemoveAsync(string riderId, CancellationToken ct = default) =>
        throw new RiderLocationUnavailableException("Rider location storage is not configured.");

    public Task<GeoPoint?> FindAsync(string riderId, CancellationToken ct = default) =>
        throw new RiderLocationUnavailableException("Rider location storage is not configured.");

    public Task<IReadOnlyList<NearbyRider>> NearestOnlineAsync(
        double latitude, double longitude, double radiusKm, int limit, CancellationToken ct = default) =>
        throw new RiderLocationUnavailableException("Rider location storage is not configured.");
}
