namespace TailorFit.Modules.Riders.Contracts;

/// <summary>
/// Creates or replaces the caller's rider details. <see cref="VehicleType"/> is Motorcycle, Bicycle or Car.
/// Operating zone is <see cref="City"/> plus <see cref="CountryCode"/>.
/// </summary>
public record SaveRiderProfileRequest(
    string VehicleType,
    string PlateNumber,
    string LicenceNumber,
    DateOnly LicenceExpiry,
    string City,
    string CountryCode);

/// <summary>
/// The full rider profile. Private: it is returned only to the rider who owns it and to admins. Customers never see
/// the licence, plate or document links.
/// </summary>
public record RiderProfileResponse(
    string RiderId,
    string UserId,
    string VehicleType,
    string PlateNumber,
    string LicenceNumber,
    DateOnly LicenceExpiry,
    string City,
    string CountryCode,
    string Status,
    string? RejectionReason,
    bool IsOnline,
    DateTimeOffset? OnlineSinceUtc,
    DateTimeOffset? LastLocationPingAtUtc,
    IReadOnlyList<RiderDocumentResponse> Documents,
    IReadOnlyList<string> MissingDocuments,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <summary><see cref="DownloadUrl"/> is a short-lived pre-signed link for the rider and admins only.</summary>
public record RiderDocumentResponse(
    string DocumentId,
    string Type,
    string ContentType,
    DateTimeOffset UploadedAtUtc,
    string? DownloadUrl);

/// <summary><see cref="Type"/> is LicencePhoto or VehiclePhoto.</summary>
public record RiderDocumentUploadRequest(string Type, string ContentType);

public record RiderDocumentUploadResponse(string DocumentId, string Type, string UploadUrl);

/// <summary>A rider in the admin KYC queue.</summary>
public record RiderReviewSummary(
    string RiderId,
    string UserId,
    string VehicleType,
    string PlateNumber,
    string City,
    string CountryCode,
    string Status,
    int DocumentCount,
    DateTimeOffset? SubmittedAtUtc);

public record RejectRiderRequest(string Reason);

public record RiderLocationPingRequest(double Latitude, double Longitude);

/// <summary>Accepted location ping; <see cref="NextPingAfterUtc"/> is when the next ping is allowed.</summary>
public record RiderLocationPingResponse(
    string RiderId,
    DateTimeOffset AcceptedAtUtc,
    DateTimeOffset NextPingAfterUtc);

/// <summary>A latitude and longitude in WGS 84 degrees.</summary>
public sealed record GeoPoint(double Latitude, double Longitude);

/// <summary>Where an online rider was at their last ping, for live tracking (T21). Never returned as is by an endpoint.</summary>
public sealed record RiderPosition(string RiderId, double Latitude, double Longitude, DateTimeOffset RecordedAtUtc);

/// <summary>
/// Another module's reaction to an accepted location ping (dispatch streams it to the customer, T21). Runs after the
/// position is stored; a failing listener is logged and never fails the ping.
/// </summary>
public interface IRiderLocationListener
{
    Task OnLocationAsync(string riderUserId, RiderPosition position, CancellationToken ct = default);
}

/// <summary>A rider near a point, used by dispatch (T20). Never returned by an API endpoint.</summary>
public sealed record NearbyRider(string RiderId, double Latitude, double Longitude, double DistanceKm);

/// <summary>
/// Short-lived rider positions kept in Redis GEO. Only riders that are online and have sent at least one location ping
/// appear in <see cref="NearestOnlineAsync"/>.
/// </summary>
public interface IRiderLocations
{
    /// <summary>False when Redis is not configured; dispatch and pings then fail with 503.</summary>
    bool IsAvailable { get; }

    /// <summary>Adds or moves a rider's position. The rider must already be online.</summary>
    Task UpdateAsync(string riderId, double latitude, double longitude, CancellationToken ct = default);

    /// <summary>Removes the rider's position when they go offline or are taken offline.</summary>
    Task RemoveAsync(string riderId, CancellationToken ct = default);

    /// <summary>The rider's last position, or null when they are offline or haven't sent one.</summary>
    Task<GeoPoint?> FindAsync(string riderId, CancellationToken ct = default);

    /// <summary>Online riders within <paramref name="radiusKm"/>, nearest first, at most <paramref name="limit"/>.</summary>
    Task<IReadOnlyList<NearbyRider>> NearestOnlineAsync(
        double latitude, double longitude, double radiusKm, int limit, CancellationToken ct = default);
}

/// <summary>Thrown by a location store that is configured but cannot be reached, so the API can answer 503.</summary>
public sealed class RiderLocationUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);

/// <summary>What other modules (dispatch, orders) may ask about a rider.</summary>
public interface IRiderDirectory
{
    Task<RiderReference?> FindByUserAsync(string userId, CancellationToken ct = default);

    Task<RiderReference?> FindAsync(string riderId, CancellationToken ct = default);

    /// <summary>The rider's last known position while online, or null (offline, no ping yet, or locations unavailable).</summary>
    Task<RiderPosition?> FindPositionAsync(string riderId, CancellationToken ct = default);

    /// <summary>All verified riders, optionally filtered by operating city (case-insensitive).</summary>
    Task<IReadOnlyList<VerifiedRiderEntry>> ListVerifiedAsync(string? city = null, CancellationToken ct = default);
}

public record RiderReference(string RiderId, string UserId, bool IsVerified, bool IsOnline, string VehicleType, DateOnly? LicenceExpiry = null, string City = "");

/// <summary>Minimal verified rider record for directory queries; never exposes plate, licence number or documents.</summary>
public record VerifiedRiderEntry(string RiderId, string UserId, string VehicleType, string City, bool IsOnline, DateOnly? LicenceExpiry);

/// <summary>
/// Safe public summary of a verified rider that a customer may pick as their preferred rider at checkout.
/// Never includes phone number, email, plate number, licence number, KYC documents or live coordinates (NDPA).
/// </summary>
public record AvailableRiderSummary(
    string RiderId,
    string DisplayName,
    string VehicleType,
    string City,
    bool IsOnline,
    int CompletedTripsWithYou);
