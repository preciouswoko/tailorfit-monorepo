using Microsoft.Extensions.DependencyInjection;
using TailorFit.BuildingBlocks.Application;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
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
    IUserDirectory users,
    IBlacklist blacklist,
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

        var contact = await users.GetContactAsync(userId, ct);
        if (contact is not null && await blacklist.IsBlacklistedAsync(new BlacklistCheck(contact.Email, contact.PhoneNumber), ct))
            return Error.Forbidden("This account is blacklisted and can't go online.");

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
/// the limit survives restarts and races; Redis holds the actual coordinate. Each accepted position is passed to the
/// <see cref="IRiderLocationListener"/>s (live tracking, T21).
/// </summary>
public sealed class PingRiderLocation(
    IRiderProfileRepository profiles,
    IRiderLocations locations,
    IServiceProvider services,
    ILogger<PingRiderLocation> logger,
    TimeProvider clock)
{
    public async Task<Result<RiderLocationPingResponse>> HandleAsync(
        string userId, RiderLocationPingRequest request, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.IsOnline) return Error.Conflict(Messages.NotOnline);

        const double maxRedisGeoLatitude = 85.05112878;
        if (!double.IsFinite(request.Latitude) || request.Latitude is < -maxRedisGeoLatitude or > maxRedisGeoLatitude
            || !double.IsFinite(request.Longitude) || request.Longitude is < -180 or > 180)
            return Error.Validation("latitude must be between -85.05112878 and 85.05112878 and longitude between -180 and 180.");

        if (!locations.IsAvailable) return Error.Unavailable(Messages.LocationUnavailable);

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (profile.IsLicenceExpired(today))
        {
            profile.GoOffline(now);
            await profiles.TrySaveChangesAsync(ct);
            try { await locations.RemoveAsync(profile.Id, ct); } catch (RiderLocationUnavailableException) { }
            return Error.Conflict(Messages.LicenceExpired);
        }
        if (!profile.CanPingLocation(now))
            return Error.TooManyRequests(
                $"Location updates are limited to once every 10 seconds. Try again after {profile.NextPingAfterUtc!.Value:O}.");

        // Save first: if another request changed the profile (for example the rider went offline), the position must
        // not reach the map.
        profile.RecordLocation(now);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        try
        {
            await locations.UpdateAsync(profile.Id, request.Latitude, request.Longitude, ct);
        }
        catch (RiderLocationUnavailableException)
        {
            return Error.Unavailable(Messages.LocationUnavailable);
        }

        await PublishAsync(userId, new RiderPosition(profile.Id, request.Latitude, request.Longitude, now), ct);
        return new RiderLocationPingResponse(profile.Id, now, profile.NextPingAfterUtc!.Value);
    }

    // Resolved when needed, not injected: listeners live in other modules that themselves read riders.
    private async Task PublishAsync(string userId, RiderPosition position, CancellationToken ct)
    {
        foreach (var listener in services.GetServices<IRiderLocationListener>())
        {
            try
            {
                await listener.OnLocationAsync(userId, position, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "{Listener} failed for a location ping from rider {RiderId}.", listener.GetType().Name, position.RiderId);
            }
        }
    }
}

/// <summary>
/// Takes riders offline when their app has gone quiet for <see cref="RiderProfile.PresenceTimeout"/> (closed, out of
/// battery or no signal), removes them from the map, and tells them, so dispatch never offers a trip to someone who left.
/// </summary>
public sealed class RiderPresenceSweep(
    IRiderProfileRepository profiles,
    IRiderLocations locations,
    INotificationPublisher notifications,
    ILogger<RiderPresenceSweep> logger)
{
    private const int BatchSize = 100;
    private const int MaxBatches = 20;

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var cutoff = now - RiderProfile.PresenceTimeout;
        var takenOffline = 0;
        for (var batch = 0; batch < MaxBatches; batch++)
        {
            var quiet = await profiles.FindQuietOnlineAsync(cutoff, BatchSize, ct);
            if (quiet.Count == 0) return takenOffline;

            foreach (var profile in quiet) profile.GoOffline(now);
            // A rider who pinged or went offline meanwhile wins: skip this batch's save and look again.
            if (!await profiles.TrySaveChangesAsync(ct)) continue;

            foreach (var profile in quiet)
            {
                takenOffline++;
                await RemoveFromMapAsync(profile.Id, ct);
                await notifications.NotifyUserAsync(
                    profile.UserId, "Rider", "You're offline for now",
                    "We haven't heard from your phone for a couple of minutes, so we've set you offline. Go online again whenever you're ready for trips.",
                    sendEmail: false, ct);
            }

            if (quiet.Count < BatchSize) return takenOffline;
        }

        return takenOffline;   // anything left waits for the next run
    }

    private async Task RemoveFromMapAsync(string riderId, CancellationToken ct)
    {
        if (!locations.IsAvailable) return;
        try
        {
            await locations.RemoveAsync(riderId, ct);
        }
        catch (RiderLocationUnavailableException ex)
        {
            // The rider is already offline in PostgreSQL, which dispatch checks before offering a trip.
            logger.LogWarning(ex, "Could not remove quiet rider {RiderId} from the location map.", riderId);
        }
    }
}
