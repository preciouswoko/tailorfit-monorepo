using System.Collections.Concurrent;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Stands in for Redis GEO so rider presence tests do not need a Redis container. It keeps the same contract:
/// only riders that were explicitly added (online and pinged) are returned, nearest first.
/// </summary>
public sealed class InMemoryRiderLocations : IRiderLocations
{
    private sealed record RiderPosition(double Latitude, double Longitude);

    private readonly ConcurrentDictionary<string, RiderPosition> _positions = new();

    public bool IsAvailable => true;

    public Task UpdateAsync(string riderId, double latitude, double longitude, CancellationToken ct = default)
    {
        _positions[riderId] = new RiderPosition(latitude, longitude);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(string riderId, CancellationToken ct = default)
    {
        _positions.TryRemove(riderId, out _);
        return Task.CompletedTask;
    }

    public Task<GeoPoint?> FindAsync(string riderId, CancellationToken ct = default) =>
        Task.FromResult(_positions.TryGetValue(riderId, out var p) ? new GeoPoint(p.Latitude, p.Longitude) : null);

    public Task<IReadOnlyList<NearbyRider>> NearestOnlineAsync(
        double latitude, double longitude, double radiusKm, int limit, CancellationToken ct = default)
    {
        IReadOnlyList<NearbyRider> nearest = _positions
            .Select(entry => new NearbyRider(
                entry.Key,
                entry.Value.Latitude,
                entry.Value.Longitude,
                DistanceKm(latitude, longitude, entry.Value.Latitude, entry.Value.Longitude)))
            .Where(rider => rider.DistanceKm <= radiusKm)
            .OrderBy(rider => rider.DistanceKm)
            .Take(Math.Max(limit, 1))
            .ToList();
        return Task.FromResult(nearest);
    }

    private static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
    {
        const double earthRadiusKm = 6371;
        var dLat = ToRadians(lat2 - lat1);
        var dLng = ToRadians(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2))
            * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return earthRadiusKm * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180;
}
