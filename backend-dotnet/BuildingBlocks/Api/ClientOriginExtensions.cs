using System.Globalization;
using System.Text.RegularExpressions;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Api;

public static partial class ClientOriginExtensions
{
    public const string DeviceIdHeader = "X-TailorFit-Device-Id";
    public const string LocationHeader = "X-TailorFit-Location";
    private const int MaxUserAgentLength = 512;

    /// <summary>Reads the caller's <see cref="ClientOrigin"/>. Malformed device ids and locations are ignored.</summary>
    public static ClientOrigin ClientOrigin(this HttpContext http)
    {
        var userAgent = http.Request.Headers.UserAgent.ToString();
        if (userAgent.Length > MaxUserAgentLength) userAgent = userAgent[..MaxUserAgentLength];

        var deviceId = http.Request.Headers[DeviceIdHeader].ToString();
        if (!DeviceIdPattern().IsMatch(deviceId)) deviceId = string.Empty;

        var (latitude, longitude) = ParseLocation(http.Request.Headers[LocationHeader].ToString());

        return new ClientOrigin(
            http.Connection.RemoteIpAddress?.ToString(),
            userAgent.Length > 0 ? userAgent : null,
            deviceId.Length > 0 ? deviceId : null,
            latitude,
            longitude);
    }

    private static (double?, double?) ParseLocation(string value)
    {
        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 2
            || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var lat)
            || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var lng)
            || lat is < -90 or > 90 || lng is < -180 or > 180)
            return (null, null);

        return (Math.Round(lat, 4), Math.Round(lng, 4));
    }

    [GeneratedRegex("^[A-Za-z0-9_-]{8,64}$")]
    private static partial Regex DeviceIdPattern();
}
