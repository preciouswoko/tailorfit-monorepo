using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Application;

/// <summary>
/// The rider sends their profile for review once the licence and vehicle photos exist and both files have really
/// reached storage. Admins are notified.
/// </summary>
public sealed class SubmitRiderForVerification(
    IRiderProfileRepository profiles,
    IObjectStorage storage,
    RiderMapper mapper,
    INotificationPublisher notifications,
    ISecurityEvents securityEvents,
    TimeProvider clock)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(
        string userId, ClientOrigin origin, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanEditKyc) return Error.Conflict($"Verification is already {profile.Status}.");

        var missing = profile.MissingDocuments();
        if (missing.Count > 0) return Error.Validation($"Upload these documents first: {string.Join(", ", missing)}.");

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (profile.IsLicenceExpired(today)) return Error.Validation(Messages.LicenceExpired);

        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);
        var unfinished = new List<string>();
        foreach (var document in profile.Documents)
        {
            if (!await storage.ExistsAsync(document.ObjectKey, ct)) unfinished.Add($"{document.Type} {document.Id}");
        }
        if (unfinished.Count > 0)
            return Error.Validation($"These uploads never finished; upload again or remove them: {string.Join(", ", unfinished)}.");

        profile.SubmitForVerification(now, today);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await securityEvents.RecordAsync(userId, SecurityEventNames.KycSubmitted, origin, profile.Id, ct);
        await notifications.NotifyRoleAsync("Admin", "Rider verification request",
            $"Rider {profile.PlateNumber} ({profile.Id}) is waiting for KYC review.", ct: ct);
        return mapper.ToProfile(profile);
    }
}

/// <summary>The admin review queue, Pending by default, oldest submission first.</summary>
public sealed class ListRidersForReview(IRiderProfileRepository profiles)
{
    public async Task<Result<PagedResponse<RiderReviewSummary>>> HandleAsync(
        string? status, PageRequest page, CancellationToken ct = default)
    {
        var filter = RiderVerificationStatus.Pending;
        if (status is not null && !WireEnum.TryParse(status, out filter))
            return Error.Validation($"status must be one of {WireEnum.Names<RiderVerificationStatus>()}.");

        var (items, total) = await profiles.SearchAsync(new RiderSearch(filter, page, OldestSubmissionFirst: true), ct);
        return new PagedResponse<RiderReviewSummary>(
            items.Select(RiderMapper.ToReviewSummary).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Everything an admin needs to decide, including short-lived links to the licence and vehicle photos.</summary>
public sealed class GetRiderForReview(IRiderProfileRepository profiles, RiderMapper mapper)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(string riderId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(riderId, ct);
        return profile is null ? Error.NotFound() : mapper.ToProfile(profile);
    }
}

/// <summary>Verifies a Pending rider. A rider whose email or phone is blacklisted can't pass KYC.</summary>
public sealed class VerifyRider(
    IRiderProfileRepository profiles,
    RiderMapper mapper,
    INotificationPublisher notifications,
    IUserDirectory users,
    IBlacklist blacklist,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(
        string adminUserId, string riderId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(riderId, ct);
        if (profile is null) return Error.NotFound();
        if (!profile.IsAwaitingReview) return Error.Conflict($"Only a Pending profile can be verified; this one is {profile.Status}.");

        var now = clock.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (profile.IsLicenceExpired(today))
            return Error.Conflict("This rider's licence has expired and can't be verified.");

        var owner = await users.GetContactAsync(profile.UserId, ct);
        if (owner is not null && await blacklist.IsBlacklistedAsync(new BlacklistCheck(owner.Email, owner.PhoneNumber), ct))
            return Error.Forbidden("This rider is blacklisted and can't be verified.");

        profile.Verify(now);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.RiderVerified, AuditSubjectTypes.Rider, profile.Id, "licence and vehicle approved", ct);
        await notifications.NotifyUserAsync(
            profile.UserId, "Rider", "You're verified",
            "Your TailorFit rider profile is verified. You can go online and receive delivery jobs.", sendEmail: true, ct);
        return mapper.ToProfile(profile);
    }
}

public sealed class RejectRider(
    IRiderProfileRepository profiles,
    IRiderLocations locations,
    RiderMapper mapper,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<RiderProfileResponse>> HandleAsync(
        string adminUserId, string riderId, RejectRiderRequest request, CancellationToken ct = default)
    {
        if (!RiderProfile.IsValidRejectionReason(request.Reason))
            return Error.Validation($"reason is required and at most {RiderProfile.MaxRejectionReasonLength} characters.");

        var profile = await profiles.FindAsync(riderId, ct);
        if (profile is null) return Error.NotFound();
        if (!profile.CanReject) return Error.Conflict($"Only a Pending or Verified profile can be rejected; this one is {profile.Status}.");

        var wasVerified = profile.Status == RiderVerificationStatus.Verified;
        var wasOnline = profile.IsOnline;
        profile.Reject(request.Reason, clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        if (wasOnline)
        {
            try { await locations.RemoveAsync(profile.Id, ct); } catch (RiderLocationUnavailableException) { }
        }

        await audit.RecordAsync(
            adminUserId, AuditActions.RiderRejected, AuditSubjectTypes.Rider, profile.Id,
            wasVerified ? $"revoked verification; reason: {profile.RejectionReason}" : $"reason: {profile.RejectionReason}", ct);
        await notifications.NotifyUserAsync(
            profile.UserId, "Rider",
            wasVerified ? "Verification revoked" : "Verification needs changes",
            wasVerified
                ? $"Your rider verification was revoked: {profile.RejectionReason} You have been taken offline until you resubmit and are re-verified."
                : $"Your KYC review was not approved: {profile.RejectionReason}",
            sendEmail: true, ct);
        return mapper.ToProfile(profile);
    }
}
