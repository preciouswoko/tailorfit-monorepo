using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Application;

/// <summary>
/// Going online needs a Verified profile and passing due diligence. The last known position is kept in Redis GEO, not
/// in PostgreSQL, and is removed when the rider goes offline.
/// </summary>
public sealed class GoOnline(
    IRiderProfileRepository profiles,
    IDueDiligence dueDiligence,
    RiderMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (profile.Status != RiderVerificationStatus.Verified) return Error.Conflict(Messages.NotVerified);
        if (profile.IsLicenceExpired(today)) return Error.Conflict(Messages.LicenceExpired);
        if (!await dueDiligence.CanRiderGoOnlineAsync(userId, ct)) return Error.Conflict(Messages.DueDiligenceIncomplete);

        profile.GoOnline(now, today);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        return mapper.ToProfile(profile);
    }
}

public sealed class GoOffline(
    IRiderProfileRepository profiles,
    IRiderLocations locations,
    RiderMapper mapper,
    TimeProvider clock)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);

        if (profile.IsOnline)
        {
            profile.GoOffline(clock.GetUtcNow());
            if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        }

        if (locations.IsAvailable)
        {
            try
            {
                await locations.RemoveAsync(profile.Id, ct);
            }
            catch (RiderLocationUnavailableException)
            {
                // The authoritative online flag is already false, so dispatch will not assign this rider.
            }
        }

        return mapper.ToProfile(profile);
    }
}

/// <summary>
/// Accepts a location while online, at most once every ten seconds per rider. PostgreSQL holds the last ping time so
/// the limit survives restarts and races; Redis holds the actual coordinate.
/// </summary>
public sealed class PingRiderLocation(
    IRiderProfileRepository profiles,
    IRiderLocations locations,
    TimeProvider clock)
{
    public async Task<Result<RiderLocationPingResponse>> HandleAsync(
        string userId, RiderLocationPingRequest request, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.IsOnline) return Error.Conflict(Messages.NotOnline);

        if (!double.IsFinite(request.Latitude) || request.Latitude is < -90 or > 90
            || !double.IsFinite(request.Longitude) || request.Longitude is < -180 or > 180)
            return Error.Validation("latitude must be between -90 and 90 and longitude between -180 and 180.");

        if (!locations.IsAvailable) return Error.Unavailable(Messages.LocationUnavailable);

        var now = clock.GetUtcNow();
        if (!profile.CanPingLocation(now))
            return Error.TooManyRequests(
                $"Location updates are limited to once every 10 seconds. Try again after {profile.NextPingAfterUtc!.Value:O}.");

        try
        {
            await locations.UpdateAsync(profile.Id, request.Latitude, request.Longitude, ct);
        }
        catch (RiderLocationUnavailableException)
        {
            return Error.Unavailable(Messages.LocationUnavailable);
        }

        profile.RecordLocation(now);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        return new RiderLocationPingResponse(profile.Id, now, profile.NextPingAfterUtc!.Value);
    }
}
