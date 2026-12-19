using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>
/// The tailor sends their profile for review once the required documents exist and every document file has really
/// reached storage (a started but unfinished upload doesn't count). Admins are notified.
/// </summary>
public sealed class SubmitForVerification(
    ITailorProfileRepository profiles,
    IObjectStorage storage,
    TailorMapper mapper,
    INotificationPublisher notifications,
    ISecurityEvents securityEvents,
    TimeProvider clock)
{
    public async Task<Result<TailorProfileResponse>> HandleAsync(string userId, ClientOrigin origin, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanEditKyc) return Error.Conflict($"Verification is already {profile.Status}.");

        var missing = profile.MissingKycDocuments();
        if (missing.Count > 0) return Error.Validation($"Upload these documents first: {string.Join(", ", missing)}.");

        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);
        var unfinished = new List<string>();
        foreach (var document in profile.KycDocuments)
        {
            if (!await storage.ExistsAsync(document.ObjectKey, ct)) unfinished.Add($"{document.Type} {document.Id}");
        }
        if (unfinished.Count > 0)
            return Error.Validation($"These uploads never finished; upload again or remove them: {string.Join(", ", unfinished)}.");

        profile.SubmitForVerification(clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await securityEvents.RecordAsync(userId, SecurityEventNames.KycSubmitted, origin, profile.Id, ct);
        await notifications.NotifyRoleAsync("Admin", "Tailor verification request", $"{profile.BusinessName} ({profile.Id}) is waiting for KYC review.", ct: ct);
        return mapper.ToProfile(profile, includeKycLinks: false);
    }
}

/// <summary>The admin review queue, Pending by default, oldest submission first.</summary>
public sealed class ListTailorsForReview(ITailorProfileRepository profiles)
{
    public async Task<Result<PagedResponse<TailorReviewSummary>>> HandleAsync(string? status, PageRequest page, CancellationToken ct = default)
    {
        var filter = VerificationStatus.Pending;
        if (status is not null && !WireEnum.TryParse(status, out filter))
            return Error.Validation($"status must be one of {WireEnum.Names<VerificationStatus>()}.");

        var (items, total) = await profiles.SearchAsync(new TailorSearch(filter, page, OldestSubmissionFirst: true), ct);
        return new PagedResponse<TailorReviewSummary>(items.Select(TailorMapper.ToReviewSummary).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Everything an admin needs to decide, including short-lived links to the KYC documents.</summary>
public sealed class GetTailorForReview(ITailorProfileRepository profiles, TailorMapper mapper)
{
    public async Task<Result<TailorProfileResponse>> HandleAsync(string tailorId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        return profile is null ? Error.NotFound() : mapper.ToProfile(profile, includeKycLinks: true);
    }
}

/// <summary>Verifies a Pending profile. A tailor whose email or phone is blacklisted can't pass KYC.</summary>
public sealed class VerifyTailor(
    ITailorProfileRepository profiles,
    TailorMapper mapper,
    INotificationPublisher notifications,
    IUserDirectory users,
    IBlacklist blacklist,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<TailorProfileResponse>> HandleAsync(string adminUserId, string tailorId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (!profile.IsAwaitingReview) return Error.Conflict($"Only a Pending profile can be verified; this one is {profile.Status}.");

        var owner = await users.GetContactAsync(profile.UserId, ct);
        if (owner is not null && await blacklist.IsBlacklistedAsync(new BlacklistCheck(owner.Email, owner.PhoneNumber), ct))
            return Error.Forbidden("This tailor is blacklisted and can't be verified.");

        profile.Verify(clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(adminUserId, AuditActions.TailorVerified, AuditSubjectTypes.Tailor, profile.Id, "KYC documents approved", ct);
        await notifications.NotifyUserAsync(
            profile.UserId, "Tailor", "You're verified", "Your TailorFit profile is verified and now visible to customers.", sendEmail: true, ct);
        return mapper.ToProfile(profile, includeKycLinks: true);
    }
}

public sealed class RejectTailor(
    ITailorProfileRepository profiles, TailorMapper mapper, INotificationPublisher notifications, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<TailorProfileResponse>> HandleAsync(
        string adminUserId, string tailorId, RejectTailorRequest request, CancellationToken ct = default)
    {
        if (!TailorProfile.IsValidRejectionReason(request.Reason))
            return Error.Validation($"reason is required and at most {TailorProfile.MaxRejectionReasonLength} characters.");

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (!profile.CanReject) return Error.Conflict($"Only a Pending or Verified profile can be rejected; this one is {profile.Status}.");

        var wasVerified = profile.Status == VerificationStatus.Verified;
        profile.Reject(request.Reason, clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.TailorRejected, AuditSubjectTypes.Tailor, profile.Id,
            wasVerified ? $"revoked verification; reason: {profile.RejectionReason}" : $"reason: {profile.RejectionReason}", ct);
        await notifications.NotifyUserAsync(
            profile.UserId, "Tailor",
            wasVerified ? "Verification revoked" : "Verification needs changes",
            wasVerified
                ? $"Your tailor verification was revoked: {profile.RejectionReason} Your profile is hidden from customers until you resubmit and are re-verified."
                : $"Your KYC review was not approved: {profile.RejectionReason}",
            sendEmail: true, ct);
        return mapper.ToProfile(profile, includeKycLinks: true);
    }
}
