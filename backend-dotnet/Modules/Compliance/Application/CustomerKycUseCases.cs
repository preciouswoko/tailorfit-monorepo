using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Compliance.Application;

public sealed class CustomerKycMapper(IObjectStorage storage, IUserDirectory users)
{
    public CustomerKycResponse ToCustomerResponse(CustomerKyc kyc) => new(
        kyc.Id,
        kyc.UserId,
        kyc.IdType.ToString(),
        ComplianceValues.Mask(kyc.IdNumber),
        kyc.Status.ToString(),
        kyc.RejectionReason,
        MapDocuments(kyc),
        kyc.MissingDocuments().Select(d => d.ToString()).ToList(),
        kyc.SubmittedAtUtc,
        kyc.ReviewedAtUtc,
        kyc.CreatedAtUtc,
        kyc.UpdatedAtUtc);

    public async Task<AdminCustomerKycSummaryResponse> ToAdminSummaryAsync(CustomerKyc kyc, CancellationToken ct)
    {
        var owner = await users.GetContactAsync(kyc.UserId, ct);
        return new AdminCustomerKycSummaryResponse(
            kyc.Id,
            kyc.UserId,
            owner?.Email ?? string.Empty,
            owner?.PhoneNumber,
            kyc.IdType.ToString(),
            kyc.Status.ToString(),
            kyc.Documents.Count,
            kyc.SubmittedAtUtc,
            kyc.ReviewedAtUtc);
    }

    public async Task<AdminCustomerKycResponse> ToAdminDetailAsync(CustomerKyc kyc, CancellationToken ct)
    {
        var owner = await users.GetContactAsync(kyc.UserId, ct);
        return new AdminCustomerKycResponse(
            kyc.Id,
            kyc.UserId,
            kyc.IdType.ToString(),
            kyc.IdNumber,
            kyc.Status.ToString(),
            kyc.RejectionReason,
            MapDocuments(kyc),
            kyc.MissingDocuments().Select(d => d.ToString()).ToList(),
            kyc.SubmittedAtUtc,
            kyc.ReviewedAtUtc,
            kyc.CreatedAtUtc,
            kyc.UpdatedAtUtc,
            owner?.Email ?? string.Empty,
            owner?.PhoneNumber,
            kyc.ReviewNotes,
            kyc.ReviewedBy);
    }

    private List<CustomerKycDocumentResponse> MapDocuments(CustomerKyc kyc) =>
        kyc.Documents
            .OrderBy(d => d.CreatedAtUtc)
            .Select(d => new CustomerKycDocumentResponse(
                d.Id,
                d.Type.ToString(),
                d.ContentType,
                d.CreatedAtUtc,
                storage.IsConfigured ? storage.CreatePresignedGetUrl(d.ObjectKey, expiresMinutes: 10) : null))
            .ToList();
}

public sealed class GetMyCustomerKyc(ICustomerKycRepository repository, CustomerKycMapper mapper)
{
    public async Task<Result<CustomerKycResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var kyc = await repository.FindByUserAsync(userId, ct);
        return kyc is null ? Error.NotFound() : mapper.ToCustomerResponse(kyc);
    }
}

public sealed class SaveMyCustomerKyc(ICustomerKycRepository repository, CustomerKycMapper mapper, TimeProvider clock)
{
    public async Task<Result<CustomerKycResponse>> HandleAsync(
        string userId, SaveCustomerKycRequest request, CancellationToken ct = default)
    {
        var (idType, idNumber, invalid) = CustomerKyc.ValidateDetails(request.IdType, request.IdNumber);
        if (invalid is not null) return Error.Validation(invalid);

        var now = clock.GetUtcNow();
        var kyc = await repository.FindByUserAsync(userId, ct);
        if (kyc is null)
        {
            kyc = CustomerKyc.Create(userId, idType!.Value, idNumber!, now);
            repository.Add(kyc);
        }
        else
        {
            if (!kyc.CanEditDetails)
                return Error.Conflict($"Your KYC details can't be edited while {kyc.Status}.");
            kyc.UpdateDetails(idType!.Value, idNumber!, now);
        }

        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        return mapper.ToCustomerResponse(kyc);
    }
}

public sealed class UploadMyCustomerKycDocument(
    ICustomerKycRepository repository,
    IObjectStorage storage,
    TimeProvider clock)
{
    private const int UploadExpiryMinutes = 15;

    public async Task<Result<CustomerKycDocumentUploadResponse>> HandleAsync(
        string userId, CustomerKycDocumentUploadRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<CustomerKycDocumentType>(request.Type, out var docType))
            return Error.Validation($"type must be one of {WireEnum.Names<CustomerKycDocumentType>()}.");

        var contentType = request.ContentType?.Trim().ToLowerInvariant();
        if (contentType is null || !CustomerKycRules.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", CustomerKycRules.AllowedContentTypes.Keys)}.");

        var kyc = await repository.FindByUserAsync(userId, ct);
        if (kyc is null) return Error.NotFound(Messages.NoCustomerKyc);
        if (!kyc.CanEditDocuments) return Error.Conflict($"KYC documents are locked while {kyc.Status}.");
        if (!kyc.HasRoomFor(docType))
            return Error.Conflict($"You already uploaded a {docType} document. Remove it before uploading a new one.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var now = clock.GetUtcNow();
        var doc = kyc.AddDocument(docType, contentType, now);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        var uploadUrl = storage.CreatePresignedPutUrl(doc.ObjectKey, contentType, UploadExpiryMinutes);
        return new CustomerKycDocumentUploadResponse(doc.Id, doc.Type.ToString(), uploadUrl, now.AddMinutes(UploadExpiryMinutes));
    }
}

public sealed class DeleteMyCustomerKycDocument(
    ICustomerKycRepository repository,
    IObjectStorage storage,
    TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string documentId, CancellationToken ct = default)
    {
        var kyc = await repository.FindByUserAsync(userId, ct);
        if (kyc is null) return Error.NotFound();
        if (!kyc.CanEditDocuments) return Error.Conflict($"KYC documents are locked while {kyc.Status}.");

        var doc = kyc.Documents.FirstOrDefault(d => d.Id == documentId);
        if (doc is null) return Error.NotFound();

        if (storage.IsConfigured) await storage.DeleteObjectsAsync([doc.ObjectKey], ct);

        kyc.RemoveDocument(documentId, clock.GetUtcNow());
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        return true;
    }
}

public sealed class SubmitMyCustomerKyc(
    ICustomerKycRepository repository,
    IObjectStorage storage,
    CustomerKycMapper mapper,
    IUserDirectory users,
    INotificationPublisher notifications,
    ISecurityEvents securityEvents,
    TimeProvider clock)
{
    public async Task<Result<CustomerKycResponse>> HandleAsync(
        string userId, ClientOrigin origin, CancellationToken ct = default)
    {
        var kyc = await repository.FindByUserAsync(userId, ct);
        if (kyc is null) return Error.NotFound(Messages.NoCustomerKyc);
        if (!kyc.CanEditDocuments) return Error.Conflict($"Verification is already {kyc.Status}.");

        var missing = kyc.MissingDocuments();
        if (missing.Count > 0) return Error.Validation($"Upload these documents first: {string.Join(", ", missing)}.");

        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);
        var unfinished = new List<string>();
        foreach (var doc in kyc.Documents)
        {
            if (!await storage.ExistsAsync(doc.ObjectKey, ct)) unfinished.Add($"{doc.Type} {doc.Id}");
        }
        if (unfinished.Count > 0)
            return Error.Validation($"These uploads never finished; upload again or remove them: {string.Join(", ", unfinished)}.");

        kyc.SubmitForVerification(clock.GetUtcNow());
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        var owner = await users.GetContactAsync(userId, ct);
        await securityEvents.RecordAsync(userId, SecurityEventNames.KycSubmitted, origin, kyc.Id, ct);
        await notifications.NotifyRoleAsync(
            UserRoles.Admin, "Customer verification request",
            $"{owner?.FullName ?? userId} ({kyc.Id}) submitted identity documents for KYC review.", ct: ct);
        return mapper.ToCustomerResponse(kyc);
    }
}

public sealed class ListCustomerKycForReview(ICustomerKycRepository repository, CustomerKycMapper mapper)
{
    public async Task<Result<PagedResponse<AdminCustomerKycSummaryResponse>>> HandleAsync(
        string? status, PageRequest page, CancellationToken ct = default)
    {
        var filter = CustomerKycStatus.Pending;
        if (!string.IsNullOrWhiteSpace(status) && !WireEnum.TryParse(status, out filter))
            return Error.Validation($"status must be one of {WireEnum.Names<CustomerKycStatus>()}.");

        var result = await repository.ListByStatusAsync(filter, page, ct);
        var items = new List<AdminCustomerKycSummaryResponse>(result.Items.Count);
        foreach (var kyc in result.Items) items.Add(await mapper.ToAdminSummaryAsync(kyc, ct));
        return new PagedResponse<AdminCustomerKycSummaryResponse>(items, result.Page, result.PageSize, result.Total);
    }
}

public sealed class GetCustomerKycForReview(ICustomerKycRepository repository, CustomerKycMapper mapper)
{
    public async Task<Result<AdminCustomerKycResponse>> HandleAsync(string kycId, CancellationToken ct = default)
    {
        var kyc = await repository.FindAsync(kycId, ct);
        return kyc is null ? Error.NotFound() : await mapper.ToAdminDetailAsync(kyc, ct);
    }
}

public sealed class VerifyCustomerKyc(
    ICustomerKycRepository repository,
    CustomerKycMapper mapper,
    IUserDirectory users,
    IBlacklist blacklist,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminCustomerKycResponse>> HandleAsync(
        string adminUserId, string kycId, VerifyCustomerKycRequest? request, CancellationToken ct = default)
    {
        var notes = request?.Notes;
        if (!CustomerKyc.IsValidNotes(notes))
            return Error.Validation($"notes is too long (max {CustomerKyc.MaxNotesLength} characters).");

        var kyc = await repository.FindAsync(kycId, ct);
        if (kyc is null) return Error.NotFound();
        if (!kyc.IsAwaitingReview)
            return Error.Conflict($"Only a Pending submission can be verified; this one is {kyc.Status}.");

        var owner = await users.GetContactAsync(kyc.UserId, ct);
        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(owner?.Email, owner?.PhoneNumber, IdNumber: kyc.IdNumber), ct))
            return Error.Forbidden("This customer is blacklisted and can't be verified.");

        kyc.Verify(adminUserId, notes, clock.GetUtcNow());
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.CustomerKycVerified, AuditSubjectTypes.CustomerKyc, kyc.Id,
            "customer identity documents approved", ct);
        await notifications.NotifyUserAsync(
            kyc.UserId, UserRoles.Customer, "Identity verified",
            "Your TailorFit identity verification has been approved.", sendEmail: true, ct);
        return await mapper.ToAdminDetailAsync(kyc, ct);
    }
}

public sealed class RejectCustomerKyc(
    ICustomerKycRepository repository,
    CustomerKycMapper mapper,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminCustomerKycResponse>> HandleAsync(
        string adminUserId, string kycId, RejectCustomerKycRequest request, CancellationToken ct = default)
    {
        if (!CustomerKyc.IsValidReason(request.Reason))
            return Error.Validation($"reason is required (max {CustomerKyc.MaxReasonLength} characters).");
        if (!CustomerKyc.IsValidNotes(request.Notes))
            return Error.Validation($"notes is too long (max {CustomerKyc.MaxNotesLength} characters).");

        var kyc = await repository.FindAsync(kycId, ct);
        if (kyc is null) return Error.NotFound();
        if (!kyc.CanReject)
            return Error.Conflict($"Only a Pending or Verified submission can be rejected; this one is {kyc.Status}.");

        var wasVerified = kyc.Status == CustomerKycStatus.Verified;
        kyc.Reject(adminUserId, request.Reason!, request.Notes, clock.GetUtcNow());
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.CustomerKycRejected, AuditSubjectTypes.CustomerKyc, kyc.Id,
            wasVerified ? $"revoked verification; reason: {kyc.RejectionReason}" : $"reason: {kyc.RejectionReason}", ct);
        await notifications.NotifyUserAsync(
            kyc.UserId, UserRoles.Customer,
            wasVerified ? "Identity verification revoked" : "Identity verification needs changes",
            wasVerified
                ? $"Your TailorFit identity verification was revoked: {kyc.RejectionReason} Please update your details and resubmit."
                : $"Your identity verification was not approved: {kyc.RejectionReason}",
            sendEmail: true, ct);
        return await mapper.ToAdminDetailAsync(kyc, ct);
    }
}
