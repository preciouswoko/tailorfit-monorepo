using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Maps;

/// <summary>
/// Driving route planner. Uses Google Maps Routes API when <c>GOOGLE_MAPS_API_KEY</c> is set, and falls back to the
/// free OpenStreetMap OSRM router (with an urban road-factor estimate if OSRM is unreachable) when no Google key is
/// configured so staging and free-tier deployments still price and track rider deliveries. Only coordinates are sent,
/// never names, phone numbers or street addresses.
/// </summary>
public sealed class GoogleRoutePlanner(IHttpClientFactory httpFactory, IConfiguration config, ILogger<GoogleRoutePlanner> logger) : IRoutePlanner
{
    public const string HttpClientName = "google-maps";
    private const double FallbackRoadFactor = 1.3;
    private const double FallbackCityMetersPerSecond = 20_000 / 3600.0;

    private readonly string? _apiKey = config["GOOGLE_MAPS_API_KEY"];
    private readonly string _baseUrl = (config["GOOGLE_ROUTES_BASE_URL"] ?? "https://routes.googleapis.com").TrimEnd('/');
    private readonly string _osrmBaseUrl = (config["OSRM_BASE_URL"] ?? "https://router.project-osrm.org").TrimEnd('/');
    private readonly bool _osrmEnabled = !string.Equals(config["OSRM_ROUTING_ENABLED"], "false", StringComparison.OrdinalIgnoreCase);

    private bool HasGoogleKey => !string.IsNullOrWhiteSpace(_apiKey);

    public bool IsConfigured => HasGoogleKey || _osrmEnabled;

    public async Task<RouteEstimate?> DriveAsync(GeoCoordinate from, GeoCoordinate to, CancellationToken ct = default)
    {
        if (!IsConfigured || !from.IsValid || !to.IsValid) return null;

        if (HasGoogleKey)
            return await DriveGoogleAsync(from, to, ct);

        return await DriveOsrmOrEstimateAsync(from, to, ct);
    }

    private async Task<RouteEstimate?> DriveGoogleAsync(GeoCoordinate from, GeoCoordinate to, CancellationToken ct)
    {
        var body = new
        {
            origin = Waypoint(from),
            destination = Waypoint(to),
            travelMode = "DRIVE",
            routingPreference = "TRAFFIC_AWARE",
            units = "METRIC"
        };

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{_baseUrl}/directions/v2:computeRoutes")
            {
                Content = JsonContent.Create(body)
            };
            request.Headers.Add("X-Goog-Api-Key", _apiKey);
            request.Headers.Add("X-Goog-FieldMask", "routes.distanceMeters,routes.duration");

            using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Google Routes returned {Status}", (int)response.StatusCode);
                return null;
            }

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!json.RootElement.TryGetProperty("routes", out var routes) || routes.ValueKind != JsonValueKind.Array || routes.GetArrayLength() == 0)
                return null;

            var route = routes[0];
            var meters = route.TryGetProperty("distanceMeters", out var d) && d.TryGetInt64(out var m) ? m : 0;
            var seconds = route.TryGetProperty("duration", out var t) ? ParseSeconds(t.GetString()) : null;
            return seconds is null ? null : new RouteEstimate(meters, seconds.Value);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            logger.LogWarning(ex, "Google Routes request failed");
            return null;
        }
    }

    private async Task<RouteEstimate> DriveOsrmOrEstimateAsync(GeoCoordinate from, GeoCoordinate to, CancellationToken ct)
    {
        var coords = string.Format(
            CultureInfo.InvariantCulture,
            "{0:F6},{1:F6};{2:F6},{3:F6}",
            from.Longitude, from.Latitude, to.Longitude, to.Latitude);
        var url = $"{_osrmBaseUrl}/route/v1/driving/{coords}?overview=false";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", "TailorFit-Api/1.0");
            using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
            if (response.IsSuccessStatusCode)
            {
                var parsed = ParseOsrmResponse(await response.Content.ReadAsStringAsync(ct));
                if (parsed is not null) return parsed;
            }
            else
            {
                logger.LogWarning("OSRM routing returned {Status}; using road-factor distance estimate", (int)response.StatusCode);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            logger.LogWarning(ex, "OSRM routing failed; using road-factor distance estimate");
        }

        return EstimateRoadDistance(from, to);
    }

    private static object Waypoint(GeoCoordinate point) =>
        new { location = new { latLng = new { latitude = point.Latitude, longitude = point.Longitude } } };

    /// <summary>Parses an OSRM route JSON payload into road meters and duration seconds.</summary>
    public static RouteEstimate? ParseOsrmResponse(string payload)
    {
        using var json = JsonDocument.Parse(payload);
        if (!json.RootElement.TryGetProperty("routes", out var routes)
            || routes.ValueKind != JsonValueKind.Array
            || routes.GetArrayLength() == 0)
            return null;

        var route = routes[0];
        if (!route.TryGetProperty("distance", out var distEl) || !distEl.TryGetDouble(out var dist) || !double.IsFinite(dist) || dist < 0)
            return null;
        if (!route.TryGetProperty("duration", out var durEl) || !durEl.TryGetDouble(out var dur) || !double.IsFinite(dur) || dur < 0)
            return null;

        return new RouteEstimate((long)Math.Round(dist), (int)Math.Ceiling(dur));
    }

    /// <summary>Fallback urban road estimate (1.3x great-circle distance at 20 km/h) when OSRM is unavailable.</summary>
    public static RouteEstimate EstimateRoadDistance(GeoCoordinate from, GeoCoordinate to)
    {
        const double earthRadiusMeters = 6_371_000;
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(to.Latitude - from.Latitude);
        var dLng = Rad(to.Longitude - from.Longitude);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(Rad(from.Latitude)) * Math.Cos(Rad(to.Latitude)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        var straight = earthRadiusMeters * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        var meters = Math.Max(500L, (long)Math.Round(straight * FallbackRoadFactor));
        var seconds = Math.Max(120, (int)Math.Ceiling(meters / FallbackCityMetersPerSecond));
        return new RouteEstimate(meters, seconds);
    }

    /// <summary>Durations come as protobuf strings such as "1234s" or "1234.5s".</summary>
    public static int? ParseSeconds(string? value) =>
        value is { Length: > 1 } && value.EndsWith('s')
        && double.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds is >= 0 and < int.MaxValue
            ? (int)Math.Ceiling(seconds)
            : null;
}
