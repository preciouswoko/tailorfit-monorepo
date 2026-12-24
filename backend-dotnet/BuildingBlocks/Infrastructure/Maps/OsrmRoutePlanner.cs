using System.Globalization;
using System.Text.Json;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Infrastructure.Maps;

/// <summary>
/// Driving routes from an OSRM server (https://project-osrm.org), used only when <c>OSRM_BASE_URL</c> names one. There is
/// no default server on purpose: the coordinates of customers and riders go to it, so it must be one TailorFit runs or has
/// an agreement with. Only coordinates are sent. No route means null, never a guess, so callers refuse to price it.
/// </summary>
public sealed class OsrmRoutePlanner(IHttpClientFactory httpFactory, IConfiguration config, ILogger<OsrmRoutePlanner> logger) : IRoutePlanner
{
    public const string HttpClientName = "osrm";
    public const string BaseUrlSetting = "OSRM_BASE_URL";

    private readonly string? _baseUrl = config[BaseUrlSetting]?.Trim().TrimEnd('/');

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_baseUrl);

    public async Task<RouteEstimate?> DriveAsync(GeoCoordinate from, GeoCoordinate to, CancellationToken ct = default)
    {
        if (!IsConfigured || !from.IsValid || !to.IsValid) return null;

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{_baseUrl}/route/v1/driving/{Point(from)};{Point(to)}?overview=false");
            request.Headers.TryAddWithoutValidation("User-Agent", "TailorFit-Api/1.0");
            using var response = await httpFactory.CreateClient(HttpClientName).SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("OSRM returned {Status}", (int)response.StatusCode);
                return null;
            }

            return ParseResponse(await response.Content.ReadAsStringAsync(ct));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            logger.LogWarning(ex, "OSRM request failed");
            return null;
        }
    }

    /// <summary>The first route's road meters and seconds, or null when OSRM found none.</summary>
    public static RouteEstimate? ParseResponse(string payload)
    {
        using var json = JsonDocument.Parse(payload);
        if (!json.RootElement.TryGetProperty("routes", out var routes) || routes.ValueKind != JsonValueKind.Array || routes.GetArrayLength() == 0)
            return null;

        return ReadAmount(routes[0], "distance") is { } meters && ReadAmount(routes[0], "duration") is { } seconds
            ? new RouteEstimate((long)Math.Round(meters), (int)Math.Ceiling(seconds))
            : null;
    }

    private static double? ReadAmount(JsonElement route, string name) =>
        route.TryGetProperty(name, out var element) && element.TryGetDouble(out var value) && double.IsFinite(value) && value >= 0
            ? value
            : null;

    private static string Point(GeoCoordinate point) =>
        string.Create(CultureInfo.InvariantCulture, $"{point.Longitude:F6},{point.Latitude:F6}");
}
