using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Application;

public sealed class GetMyRiderProfile(IRiderProfileRepository profiles, RiderMapper mapper)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        return profile is null ? Error.NotFound(Messages.NoProfile) : mapper.ToProfile(profile);
    }
}

/// <summary>
/// Creates the caller's profile on first save, then updates it. A Verified rider who changes their vehicle, licence or
/// operating zone goes back to Pending, is taken offline, and admins are notified.
/// </summary>
public sealed class SaveMyRiderProfile(
    IRiderProfileRepository profiles,
    IRiderLocations locations,
    RiderMapper mapper,
    INotificationPublisher notifications,
    TimeProvider clock)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(
        string userId, SaveRiderProfileRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<VehicleType>(request.VehicleType, out var vehicleType))
            return Error.Validation($"vehicleType must be one of {WireEnum.Names<VehicleType>()}.");

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var details = new RiderDetails(
            vehicleType,
            Clean(request.PlateNumber)?.ToUpperInvariant() ?? string.Empty,
            Clean(request.LicenceNumber)?.ToUpperInvariant() ?? string.Empty,
            request.LicenceExpiry,
            Clean(request.City) ?? string.Empty,
            Clean(request.CountryCode)?.ToUpperInvariant() ?? string.Empty);

        var problem = details.Validate(today);
        if (problem is not null) return Error.Validation(problem);

        var profile = await profiles.FindByUserAsync(userId, ct);
        var wasOnline = profile?.IsOnline == true;
        var sentForReview = false;
        if (profile is null)
        {
            profile = RiderProfile.Create(userId, details, now);
            profiles.Add(profile);
        }
        else
        {
            if (profile.Status == RiderVerificationStatus.Pending)
                return Error.Conflict("Your profile is under KYC review and can't be edited until the review finishes.");
            sentForReview = profile.UpdateDetails(details, now);
        }

        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        if (wasOnline && !profile.IsOnline) await RemoveStaleLocationAsync(profile.Id, ct);
        if (sentForReview)
            await notifications.NotifyRoleAsync("Admin", "Rider re-verification request",
                $"Rider {profile.PlateNumber} ({profile.Id}) changed their vehicle or licence details and is waiting for KYC review.",
                ct: ct);

        return mapper.ToProfile(profile);
    }

    private async Task RemoveStaleLocationAsync(string riderId, CancellationToken ct)
    {
        if (!locations.IsAvailable) return;
        try
        {
            await locations.RemoveAsync(riderId, ct);
        }
        catch (RiderLocationUnavailableException)
        {
            // The profile is already offline in PostgreSQL; a stale GEO entry is harmless while Redis is unreachable.
        }
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
