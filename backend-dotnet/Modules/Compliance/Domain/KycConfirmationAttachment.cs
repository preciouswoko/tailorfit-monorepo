namespace TailorFit.Modules.Compliance.Domain;

public enum KycConfirmationSubjectType
{
    Customer,
    Tailor,
    Rider,
    Guarantor
}

public static class KycConfirmationRules
{
    public const int MaxSubjectIdLength = 64;
    public const int MaxFileNameLength = 160;
    public const int MaxNoteLength = 500;

    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
        ["application/pdf"] = "pdf",
    };
}

public sealed record KycConfirmationUploadSpec(
    KycConfirmationSubjectType SubjectType,
    string SubjectId,
    string ContentType,
    string FileName,
    string? Note);

/// <summary>
/// Optional confirmation file attached by an admin while reviewing or auditing any KYC record
/// (Customer, Tailor, Rider, or Guarantor) — e.g. manual NIMC/CAC/FRSC verification screenshots or slips.
/// Admin-only; never returned to non-admin callers.
/// </summary>
public sealed class KycConfirmationAttachment
{
    private KycConfirmationAttachment() { }

    public string Id { get; private set; } = ComplianceIds.New("KCA");
    public KycConfirmationSubjectType SubjectType { get; private set; }
    public string SubjectId { get; private set; } = string.Empty;
    public string ObjectKey { get; private set; } = string.Empty;
    public string FileName { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public string? Note { get; private set; }
    public string UploadedBy { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static (KycConfirmationUploadSpec? Spec, string? Error) Validate(
        string? subjectType, string? subjectId, string? contentType, string? fileName, string? note)
    {
        var parsedType = Enum.GetValues<KycConfirmationSubjectType>()
            .Select(t => (KycConfirmationSubjectType?)t)
            .FirstOrDefault(t => string.Equals(t.ToString(), subjectType?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (parsedType is null)
            return (null, $"subjectType must be one of {string.Join(", ", Enum.GetNames<KycConfirmationSubjectType>())}.");

        var trimmedSubjectId = subjectId?.Trim();
        if (string.IsNullOrWhiteSpace(trimmedSubjectId) || trimmedSubjectId.Length > KycConfirmationRules.MaxSubjectIdLength)
            return (null, $"subjectId is required (max {KycConfirmationRules.MaxSubjectIdLength} characters).");

        var normalizedContentType = contentType?.Trim().ToLowerInvariant();
        if (normalizedContentType is null || !KycConfirmationRules.AllowedContentTypes.ContainsKey(normalizedContentType))
            return (null, $"contentType must be one of {string.Join(", ", KycConfirmationRules.AllowedContentTypes.Keys)}.");

        var cleanName = Path.GetFileName(fileName?.Trim() ?? string.Empty);
        if (string.IsNullOrWhiteSpace(cleanName) || cleanName.Length > KycConfirmationRules.MaxFileNameLength)
            return (null, $"fileName is required (max {KycConfirmationRules.MaxFileNameLength} characters).");

        var trimmedNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmedNote is not null && trimmedNote.Length > KycConfirmationRules.MaxNoteLength)
            return (null, $"note must be at most {KycConfirmationRules.MaxNoteLength} characters.");

        return (new KycConfirmationUploadSpec(parsedType.Value, trimmedSubjectId, normalizedContentType, cleanName, trimmedNote), null);
    }

    public static KycConfirmationAttachment Create(KycConfirmationUploadSpec spec, string adminUserId, DateTimeOffset now)
    {
        var attachment = new KycConfirmationAttachment
        {
            SubjectType = spec.SubjectType,
            SubjectId = spec.SubjectId,
            FileName = spec.FileName,
            ContentType = spec.ContentType,
            Note = spec.Note,
            UploadedBy = adminUserId,
            CreatedAtUtc = now,
        };
        var ext = KycConfirmationRules.AllowedContentTypes[spec.ContentType];
        attachment.ObjectKey = $"kyc-confirmations/{spec.SubjectType.ToString().ToLowerInvariant()}/{spec.SubjectId}/{attachment.Id}.{ext}";
        return attachment;
    }
}
