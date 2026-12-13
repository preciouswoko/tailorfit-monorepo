namespace TailorFit.BuildingBlocks.Application;

/// <summary>
/// Straight-line (haversine) distances and latitude/longitude bounding boxes shared across modules
/// without crossing module boundaries.
/// </summary>
public static class GeoDistance
{
    private const double EarthRadiusMeters = 6_371_000.0;
    private const double KmPerDegreeLatitude = 111.32;

    public static bool IsValidCoordinates(double latitude, double longitude) =>
        double.IsFinite(latitude)
        && double.IsFinite(longitude)
        && latitude is >= -90.0 and <= 90.0
        && longitude is >= -180.0 and <= 180.0;

    public static double DistanceMeters(double lat1, double lng1, double lat2, double lng2)
    {
        static double Rad(double degrees) => degrees * Math.PI / 180.0;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2.0) * Math.Sin(dLat / 2.0)
            + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2.0) * Math.Sin(dLng / 2.0);
        return EarthRadiusMeters * 2.0 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(Math.Max(0.0, 1.0 - a)));
    }

    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2) =>
        DistanceMeters(lat1, lng1, lat2, lng2) / 1000.0;

    public static GeoBoundingBox BoundingBox(double latitude, double longitude, double radiusKm)
    {
        var latDelta = radiusKm / KmPerDegreeLatitude;
        var minLat = Math.Max(-90.0, latitude - latDelta);
        var maxLat = Math.Min(90.0, latitude + latDelta);

        var cosLat = Math.Cos(latitude * Math.PI / 180.0);
        if (Math.Abs(cosLat) < 1e-6)
            return new GeoBoundingBox(minLat, maxLat, -180.0, 180.0);

        var lngDelta = radiusKm / (KmPerDegreeLatitude * Math.Abs(cosLat));
        if (lngDelta >= 180.0 || longitude - lngDelta < -180.0 || longitude + lngDelta > 180.0)
            return new GeoBoundingBox(minLat, maxLat, -180.0, 180.0);

        return new GeoBoundingBox(minLat, maxLat, longitude - lngDelta, longitude + lngDelta);
    }
}

public readonly record struct GeoBoundingBox(
    double MinLatitude,
    double MaxLatitude,
    double MinLongitude,
    double MaxLongitude);
