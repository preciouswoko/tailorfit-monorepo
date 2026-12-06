namespace TailorFit.BuildingBlocks.Application;

/// <summary>A point on the map in WGS 84 degrees.</summary>
public sealed record GeoCoordinate(double Latitude, double Longitude)
{
    public bool IsValid =>
        double.IsFinite(Latitude) && double.IsFinite(Longitude) && Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

/// <summary>A driving route: road distance and the travel time expected now, with traffic where the provider knows it.</summary>
public sealed record RouteEstimate(long DistanceMeters, int DurationSeconds);

/// <summary>
/// Road routing behind one interface so the maps provider can change (Google today; Mapbox or HERE later) and so it
/// works for addresses in any country. Delivery prices use road distance, never straight-line distance.
/// </summary>
public interface IRoutePlanner
{
    /// <summary>False when no provider is configured; callers then refuse to price a delivery rather than guess.</summary>
    bool IsConfigured { get; }

    /// <summary>The driving route between two points, or null when the provider has none or can't be reached.</summary>
    Task<RouteEstimate?> DriveAsync(GeoCoordinate from, GeoCoordinate to, CancellationToken ct = default);
}
