using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Maps;

/// <summary>
/// Google Maps Routes API (https://developers.google.com/maps/documentation/routes): computeRoutes for a traffic-aware
/// driving route. Only coordinates are sent, never names, phone numbers or street addresses. The key stays on the server.
/// </summary>
public sealed class GoogleRoutePlanner(IHttpClientFactory httpFactory, IConfiguration config, ILogger<GoogleRoutePlanner> logger) : IRoutePlanner
{
    public const string HttpClientName = "google-maps";

    private readonly string? _apiKey = config["GOOGLE_MAPS_API_KEY"];
    private readonly string _baseUrl = (config["GOOGLE_ROUTES_BASE_URL"] ?? "https://routes.googleapis.com").TrimEnd('/');

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task<RouteEstimate?> DriveAsync(GeoCoordinate from, GeoCoordinate to, CancellationToken ct = default)
    {
        if (!IsConfigured || !from.IsValid || !to.IsValid) return null;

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

    private static object Waypoint(GeoCoordinate point) =>
        new { location = new { latLng = new { latitude = point.Latitude, longitude = point.Longitude } } };

    /// <summary>Durations come as protobuf strings such as "1234s" or "1234.5s".</summary>
    public static int? ParseSeconds(string? value) =>
        value is { Length: > 1 } && value.EndsWith('s')
        && double.TryParse(value[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds is >= 0 and < int.MaxValue
            ? (int)Math.Ceiling(seconds)
            : null;
}
