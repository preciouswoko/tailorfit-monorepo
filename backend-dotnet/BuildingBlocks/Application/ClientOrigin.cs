namespace TailorFit.BuildingBlocks.Application;

/// <summary>
/// Where a request came from: client IP (after the trusted proxy's forwarded header), User-Agent, the app's install id
/// (X-TailorFit-Device-Id) and, when the user allows it, the device-reported location (X-TailorFit-Location).
/// The device id and location are client-supplied: useful signals and evidence, never proof.
/// </summary>
public sealed record ClientOrigin(
    string? IpAddress,
    string? UserAgent,
    string? DeviceId = null,
    double? Latitude = null,
    double? Longitude = null)
{
    public static readonly ClientOrigin Unknown = new(null, null);
}
