using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Compliance.Application;

/// <summary>Due diligence levels, from least to most checked.</summary>
public static class DueDiligenceLevels
{
    public const string None = "None";
    public const string Basic = "Basic";
    public const string Verified = "Verified";
}

internal static class UserRoles
{
    public const string Customer = "Customer";
    public const string Tailor = "Tailor";
    public const string Rider = "Rider";
    public const string Admin = "Admin";
}

/// <summary>
/// Works out a user's level. None, then Basic once the account has a phone number and a next of kin, then Verified
/// once the role's own checks pass: a customer's KYC is verified; a tailor's KYC is verified; a rider has given
/// <see cref="Guarantor.MaxPerUser"/> guarantors and at least one passed investigation.
/// </summary>
public sealed class DueDiligenceAssessor(
    INextOfKinRepository nextOfKin,
    IGuarantorRepository guarantors,
    ICustomerKycRepository customerKycs,
    ITailorDirectory tailors,
    IUserDirectory users) : IDueDiligence
{
    public async Task<DueDiligenceStatusResponse> AssessAsync(UserContact user, bool maskIdNumbers, CancellationToken ct = default)
    {
        var kin = await nextOfKin.FindAsync(user.UserId, ct);
        var list = await guarantors.ListForUserAsync(user.UserId, ct);
        var isRider = user.Role == UserRoles.Rider;

        var basicMissing = new List<string>();
        if (string.IsNullOrWhiteSpace(user.PhoneNumber)) basicMissing.Add("Add your phone number to your account.");
        if (kin is null) basicMissing.Add("Add your next of kin.");

        var verifiedMissing = new List<string>();
        switch (user.Role)
        {
            case UserRoles.Customer:
                if ((await customerKycs.FindByUserAsync(user.UserId, ct))?.Status != CustomerKycStatus.Verified)
                    verifiedMissing.Add("Verify your identity (KYC).");
                break;
            case UserRoles.Tailor:
                if ((await tailors.FindByUserAsync(user.UserId, ct))?.IsVerified != true)
                    verifiedMissing.Add("Get your tailor profile verified (KYC).");
                break;
            case UserRoles.Rider:
                verifiedMissing.AddRange(RiderGuarantorGaps(list));
                break;
        }

        var level = basicMissing.Count > 0 ? DueDiligenceLevels.None
            : verifiedMissing.Count > 0 || user.Role is not (UserRoles.Customer or UserRoles.Tailor or UserRoles.Rider) ? DueDiligenceLevels.Basic
            : DueDiligenceLevels.Verified;

        return new DueDiligenceStatusResponse(
            user.UserId,
            user.Role,
            level,
            basicMissing.Concat(verifiedMissing).ToList(),
            kin is null ? null : new NextOfKinResponse(kin.FullName, kin.Relationship, kin.PhoneNumber, kin.Address),
            list.Select(g => GuarantorMapping.ToResponse(g, maskIdNumbers)).ToList(),
            isRider ? Guarantor.MaxPerUser : 0,
            isRider && RiderGuarantorGaps(list).Count == 0);
    }

    public async Task<string> GetLevelAsync(string userId, CancellationToken ct = default) =>
        await users.GetContactAsync(userId, ct) is { } user
            ? (await AssessAsync(user, maskIdNumbers: true, ct)).Level
            : DueDiligenceLevels.None;

    public async Task<bool> CanRiderGoOnlineAsync(string userId, CancellationToken ct = default) =>
        RiderGuarantorGaps(await guarantors.ListForUserAsync(userId, ct)).Count == 0;

    /// <summary>A rider gives 2 guarantors and at least one must pass investigation.</summary>
    private static List<string> RiderGuarantorGaps(IReadOnlyList<Guarantor> list)
    {
        var gaps = new List<string>();
        var toAdd = Guarantor.MaxPerUser - list.Count;
        if (toAdd > 0) gaps.Add(toAdd == 1 ? "Add 1 more guarantor." : $"Add {toAdd} guarantors.");
        if (!list.Any(g => g.Status == GuarantorStatus.Verified))
            gaps.Add("At least one guarantor must pass our investigation.");
        return gaps;
    }
}

public sealed class GetMyDueDiligence(IUserDirectory users, DueDiligenceAssessor assessor)
{
    public async Task<Result<DueDiligenceStatusResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.GetContactAsync(userId, ct);
        return user is null ? Error.NotFound() : await assessor.AssessAsync(user, maskIdNumbers: true, ct);
    }
}

/// <summary>Everything an admin needs, with ID numbers in full.</summary>
public sealed class GetUserDueDiligence(IUserDirectory users, DueDiligenceAssessor assessor)
{
    public async Task<Result<DueDiligenceStatusResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.GetContactAsync(userId, ct);
        return user is null ? Error.NotFound() : await assessor.AssessAsync(user, maskIdNumbers: false, ct);
    }
}

public sealed class SaveNextOfKin(INextOfKinRepository repository, GetMyDueDiligence status, TimeProvider clock)
{
    public async Task<Result<DueDiligenceStatusResponse>> HandleAsync(
        string userId, NextOfKinRequest request, CancellationToken ct = default)
    {
        var error = NextOfKin.Validate(request.FullName, request.Relationship, request.PhoneNumber, request.Address);
        if (error is not null) return Error.Validation(error);

        var now = clock.GetUtcNow();
        var existing = await repository.FindAsync(userId, ct);
        if (existing is null)
            repository.Add(NextOfKin.Create(userId, request.FullName!, request.Relationship!, request.PhoneNumber!, request.Address!, now));
        else
            existing.Update(request.FullName!, request.Relationship!, request.PhoneNumber!, request.Address!, now);

        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        return await status.HandleAsync(userId, ct);
    }
}

/// <summary>Checks shared by adding and changing a guarantor.</summary>
public sealed class GuarantorChecks(IUserDirectory users, IBlacklist blacklist)
{
    /// <summary>The validated details and the owner, or the error to return.</summary>
    public async Task<(GuarantorDetails? Details, UserContact? Owner, Error? Error)> CheckAsync(
        string userId, GuarantorRequest request, IReadOnlyList<Guarantor> others, CancellationToken ct)
    {
        var (details, invalid) = Guarantor.Validate(
            request.FullName, request.PhoneNumber, request.Email, request.Address, request.Occupation,
            request.Relationship, request.IdType, request.IdNumber);
        if (details is null) return (null, null, Error.Validation(invalid));

        var owner = await users.GetContactAsync(userId, ct);
        if (owner is null) return (null, null, Error.NotFound());
        if (details.PhoneNumber == owner.PhoneNumber || details.Email == owner.Email)
            return (null, null, Error.Validation("You can't be your own guarantor. Give someone else's details."));
        if (others.Any(g => g.PhoneNumber == details.PhoneNumber || g.IdNumber == details.IdNumber))
            return (null, null, Error.Validation("Your guarantors must be two different people."));

        if (await IsBlacklistedAsync(details, ct)) return (null, null, Error.Forbidden(Messages.GuarantorBlacklisted));
        return (details, owner, null);
    }

    public Task<bool> IsBlacklistedAsync(GuarantorDetails details, CancellationToken ct) =>
        blacklist.IsBlacklistedAsync(new BlacklistCheck(details.Email, details.PhoneNumber, IdNumber: details.IdNumber), ct);
}

/// <summary>Adds a guarantor in a free slot and asks admins to investigate.</summary>
public sealed class AddGuarantor(
    IGuarantorRepository guarantors, GuarantorChecks checks, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<GuarantorResponse>> HandleAsync(string userId, GuarantorRequest request, CancellationToken ct = default)
    {
        var existing = await guarantors.ListForUserAsync(userId, ct);
        if (existing.Count >= Guarantor.MaxPerUser)
            return Error.Validation($"You already have {Guarantor.MaxPerUser} guarantors. Change or remove one instead.");

        var (details, owner, error) = await checks.CheckAsync(userId, request, existing, ct);
        if (error is not null) return error;

        var slot = Enumerable.Range(1, Guarantor.MaxPerUser).First(s => existing.All(g => g.Slot != s));
        var guarantor = Guarantor.Add(userId, slot, details!, clock.GetUtcNow());
        guarantors.Add(guarantor);
        if (!await guarantors.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await NotifyAdminsAsync(notifications, owner!, ct);
        return GuarantorMapping.ToResponse(guarantor, maskIdNumber: true);
    }

    internal static Task NotifyAdminsAsync(INotificationPublisher notifications, UserContact owner, CancellationToken ct) =>
        notifications.NotifyRoleAsync(
            UserRoles.Admin, "Guarantor to investigate", $"{owner.FullName} ({owner.Role}, {owner.UserId}) submitted a guarantor.", ct: ct);
}

/// <summary>Corrects a Pending or Rejected guarantor; it goes back to Pending and admins investigate again.</summary>
public sealed class ChangeGuarantor(
    IGuarantorRepository guarantors, GuarantorChecks checks, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<GuarantorResponse>> HandleAsync(
        string userId, string guarantorId, GuarantorRequest request, CancellationToken ct = default)
    {
        var existing = await guarantors.ListForUserAsync(userId, ct);
        var guarantor = existing.FirstOrDefault(g => g.Id == guarantorId);
        if (guarantor is null) return Error.NotFound();
        if (!guarantor.IsEditableByUser) return Error.Conflict("A verified guarantor can't be changed. Contact support.");

        var (details, owner, error) = await checks.CheckAsync(userId, request, existing.Where(g => g != guarantor).ToList(), ct);
        if (error is not null) return error;

        guarantor.Change(details!, clock.GetUtcNow());
        if (!await guarantors.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await AddGuarantor.NotifyAdminsAsync(notifications, owner!, ct);
        return GuarantorMapping.ToResponse(guarantor, maskIdNumber: true);
    }
}

public sealed class RemoveGuarantor(IGuarantorRepository guarantors, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string guarantorId, CancellationToken ct = default)
    {
        var guarantor = await guarantors.FindAsync(guarantorId, ct);
        if (guarantor is null || guarantor.UserId != userId || guarantor.RemovedAtUtc is not null) return Error.NotFound();
        if (!guarantor.IsEditableByUser) return Error.Conflict("A verified guarantor can't be removed. Contact support.");

        guarantor.Remove(clock.GetUtcNow());
        if (!await guarantors.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        return true;
    }
}

/// <summary>The investigation queue, Pending by default, oldest submission first.</summary>
public sealed class ListGuarantorsForReview(IGuarantorRepository guarantors, AdminGuarantorMapper mapper)
{
    public async Task<Result<PagedResponse<AdminGuarantorResponse>>> HandleAsync(
        string? status, PageRequest page, CancellationToken ct = default)
    {
        var filter = GuarantorStatus.Pending;
        if (!string.IsNullOrWhiteSpace(status) && !WireEnum.TryParse(status, out filter))
            return Error.Validation($"status must be one of {WireEnum.Names<GuarantorStatus>()}.");

        var result = await guarantors.ListByStatusAsync(filter, page, ct);
        var items = new List<AdminGuarantorResponse>();
        foreach (var guarantor in result.Items) items.Add(await mapper.ToResponseAsync(guarantor, ct));
        return new PagedResponse<AdminGuarantorResponse>(items, result.Page, result.PageSize, result.Total);
    }
}

/// <summary>Records a passed investigation. Contact, ID and address must all be checked, and nothing may be blacklisted.</summary>
public sealed class VerifyGuarantor(
    IGuarantorRepository guarantors,
    GuarantorChecks checks,
    AdminGuarantorMapper mapper,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminGuarantorResponse>> HandleAsync(
        string adminUserId, string guarantorId, VerifyGuarantorRequest request, CancellationToken ct = default)
    {
        if (!request.ContactChecked || !request.IdChecked || !request.AddressChecked)
            return Error.Validation("Check the guarantor's contact, ID and address before verifying.");
        if (!Guarantor.IsValidNotes(request.Notes))
            return Error.Validation($"notes is too long (max {Guarantor.MaxNotesLength} characters).");

        var guarantor = await guarantors.FindAsync(guarantorId, ct);
        if (guarantor is null || guarantor.RemovedAtUtc is not null) return Error.NotFound();
        if (guarantor.Status != GuarantorStatus.Pending)
            return Error.Conflict($"Only a Pending guarantor can be verified; this one is {guarantor.Status}.");

        var details = new GuarantorDetails(
            guarantor.FullName, guarantor.PhoneNumber, guarantor.Email, guarantor.Address, guarantor.Occupation,
            guarantor.Relationship, guarantor.IdType, guarantor.IdNumber);
        if (await checks.IsBlacklistedAsync(details, ct)) return Error.Forbidden(Messages.GuarantorBlacklisted);

        guarantor.Verify(adminUserId, request.Notes, clock.GetUtcNow());
        if (!await guarantors.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.GuarantorVerified, AuditSubjectTypes.Guarantor, guarantor.Id,
            "contact, ID and address checks passed", ct);
        var response = await mapper.ToResponseAsync(guarantor, ct);
        await notifications.NotifyUserAsync(
            guarantor.UserId, response.UserRole, "Guarantor verified",
            $"We confirmed {guarantor.FullName} as your guarantor.", sendEmail: true, ct);
        return response;
    }
}

/// <summary>Records a failed investigation. The user sees the reason and can correct the details or replace the guarantor.</summary>
public sealed class RejectGuarantor(
    IGuarantorRepository guarantors, AdminGuarantorMapper mapper, INotificationPublisher notifications,
    IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<AdminGuarantorResponse>> HandleAsync(
        string adminUserId, string guarantorId, RejectGuarantorRequest request, CancellationToken ct = default)
    {
        if (!Guarantor.IsValidReason(request.Reason))
            return Error.Validation($"reason is required (max {Guarantor.MaxReasonLength} characters).");
        if (!Guarantor.IsValidNotes(request.Notes))
            return Error.Validation($"notes is too long (max {Guarantor.MaxNotesLength} characters).");

        var guarantor = await guarantors.FindAsync(guarantorId, ct);
        if (guarantor is null || guarantor.RemovedAtUtc is not null) return Error.NotFound();
        if (!guarantor.CanReject)
            return Error.Conflict($"Only a Pending or Verified guarantor can be rejected; this one is {guarantor.Status}.");

        var wasVerified = guarantor.Status == GuarantorStatus.Verified;
        guarantor.Reject(adminUserId, request.Reason!, request.Notes, clock.GetUtcNow());
        if (!await guarantors.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.GuarantorRejected, AuditSubjectTypes.Guarantor, guarantor.Id,
            wasVerified ? $"revoked verification; reason: {guarantor.RejectionReason}" : $"reason: {guarantor.RejectionReason}", ct);
        var response = await mapper.ToResponseAsync(guarantor, ct);
        await notifications.NotifyUserAsync(
            guarantor.UserId, response.UserRole,
            wasVerified ? "Guarantor verification revoked" : "Guarantor not accepted",
            wasVerified
                ? $"Verification for {guarantor.FullName} was revoked: {guarantor.RejectionReason} Update their details or add another guarantor."
                : $"We couldn't confirm {guarantor.FullName}: {guarantor.RejectionReason} Update their details or add another guarantor.",
            sendEmail: true, ct);
        return response;
    }
}

public sealed class AdminGuarantorMapper(IUserDirectory users)
{
    public async Task<AdminGuarantorResponse> ToResponseAsync(Guarantor g, CancellationToken ct)
    {
        var owner = await users.GetContactAsync(g.UserId, ct);
        return new AdminGuarantorResponse(
            g.Id, g.FullName, g.PhoneNumber, g.Email, g.Address, g.Occupation, g.Relationship, g.IdType.ToString(), g.IdNumber,
            g.Status.ToString(), g.RejectionReason, g.CreatedAtUtc, g.DecidedAtUtc,
            g.UserId, owner?.Email ?? string.Empty, owner?.Role ?? string.Empty,
            new GuarantorInvestigationResponse(g.ContactChecked, g.IdChecked, g.AddressChecked, g.InvestigationNotes, g.DecidedBy));
    }
}

internal static class GuarantorMapping
{
    public static GuarantorResponse ToResponse(Guarantor g, bool maskIdNumber) => new(
        g.Id, g.FullName, g.PhoneNumber, g.Email, g.Address, g.Occupation, g.Relationship, g.IdType.ToString(),
        maskIdNumber ? ComplianceValues.Mask(g.IdNumber) : g.IdNumber,
        g.Status.ToString(), g.RejectionReason, g.CreatedAtUtc, g.DecidedAtUtc);
}
