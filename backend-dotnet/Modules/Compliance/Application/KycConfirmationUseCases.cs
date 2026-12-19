using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Domain;

namespace TailorFit.Modules.Compliance.Application;

public sealed class ListKycConfirmations(
    IKycConfirmationAttachmentRepository repository,
    IObjectStorage storage)
{
    public async Task<Result<IReadOnlyList<KycConfirmationAttachmentResponse>>> HandleAsync(
        string? subjectType, string? subjectId, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<KycConfirmationSubjectType>(subjectType, out var parsedType))
            return Error.Validation($"subjectType must be one of {WireEnum.Names<KycConfirmationSubjectType>()}.");

        var trimmedSubjectId = subjectId?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedSubjectId) || trimmedSubjectId.Length > KycConfirmationRules.MaxSubjectIdLength)
            return Error.Validation($"subjectId is required (max {KycConfirmationRules.MaxSubjectIdLength} characters).");

        var items = await repository.ListAsync(parsedType, trimmedSubjectId, ct);
        var mapped = items.Select(a => new KycConfirmationAttachmentResponse(
            a.Id,
            a.SubjectType.ToString(),
            a.SubjectId,
            a.FileName,
            a.ContentType,
            a.Note,
            a.UploadedBy,
            a.CreatedAtUtc,
            storage.IsConfigured ? storage.CreatePresignedGetUrl(a.ObjectKey, expiresMinutes: 10) : null)).ToList();

        return mapped;
    }
}

public sealed class RequestKycConfirmationUpload(
    IKycConfirmationAttachmentRepository repository,
    IObjectStorage storage,
    IAuditLog audit,
    TimeProvider clock)
{
    private const int UploadExpiryMinutes = 15;

    public async Task<Result<KycConfirmationUploadResponse>> HandleAsync(
        string adminUserId, RequestKycConfirmationUploadRequest request, CancellationToken ct = default)
    {
        var (spec, invalid) = KycConfirmationAttachment.Validate(
            request.SubjectType, request.SubjectId, request.ContentType, request.FileName, request.Note);
        if (spec is null) return Error.Validation(invalid);
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var now = clock.GetUtcNow();
        var attachment = KycConfirmationAttachment.Create(spec, adminUserId, now);
        repository.Add(attachment);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.KycConfirmationUploaded, AuditSubjectTypes.KycConfirmation, attachment.Id,
            $"{attachment.SubjectType}:{attachment.SubjectId} file={attachment.FileName}", ct);

        var uploadUrl = storage.CreatePresignedPutUrl(attachment.ObjectKey, attachment.ContentType, UploadExpiryMinutes);
        return new KycConfirmationUploadResponse(attachment.Id, uploadUrl, now.AddMinutes(UploadExpiryMinutes));
    }
}

public sealed class DeleteKycConfirmation(
    IKycConfirmationAttachmentRepository repository,
    IObjectStorage storage,
    IAuditLog audit)
{
    public async Task<Result<bool>> HandleAsync(string adminUserId, string attachmentId, CancellationToken ct = default)
    {
        var attachment = await repository.FindAsync(attachmentId, ct);
        if (attachment is null) return Error.NotFound();

        if (storage.IsConfigured) await storage.DeleteObjectsAsync([attachment.ObjectKey], ct);

        repository.Remove(attachment);
        if (!await repository.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId, AuditActions.KycConfirmationRemoved, AuditSubjectTypes.KycConfirmation, attachment.Id,
            $"{attachment.SubjectType}:{attachment.SubjectId} file={attachment.FileName}", ct);
        return true;
    }
}
