namespace TailorFit.Modules.Compliance.Contracts;

public record NextOfKinRequest(string? FullName, string? Relationship, string? PhoneNumber, string? Address);

public record NextOfKinResponse(string FullName, string Relationship, string PhoneNumber, string Address);

public record GuarantorRequest(
    string? FullName,
    string? PhoneNumber,
    string? Email,
    string? Address,
    string? Occupation,
    string? Relationship,
    string? IdType,
    string? IdNumber);

public record GuarantorResponse(
    string Id,
    string FullName,
    string PhoneNumber,
    string? Email,
    string Address,
    string Occupation,
    string Relationship,
    string IdType,
    string IdNumber,
    string Status,
    string? RejectionReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DecidedAtUtc);

public record GuarantorInvestigationResponse(
    bool ContactChecked, bool IdChecked, bool AddressChecked, string? Notes, string? DecidedBy);

public record AdminGuarantorResponse(
    string Id,
    string FullName,
    string PhoneNumber,
    string? Email,
    string Address,
    string Occupation,
    string Relationship,
    string IdType,
    string IdNumber,
    string Status,
    string? RejectionReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DecidedAtUtc,
    string UserId,
    string UserEmail,
    string UserRole,
    GuarantorInvestigationResponse Investigation);

public record VerifyGuarantorRequest(bool ContactChecked, bool IdChecked, bool AddressChecked, string? Notes);

public record RejectGuarantorRequest(string? Reason, string? Notes);

public record DueDiligenceStatusResponse(
    string UserId,
    string Role,
    string Level,
    IReadOnlyList<string> Missing,
    NextOfKinResponse? NextOfKin,
    IReadOnlyList<GuarantorResponse> Guarantors,
    int GuarantorsRequired,
    bool CanRiderGoOnline);

public record CreateBlacklistEntryRequest(string? Kind, string? Value, string? Reason, string? Evidence);

public record RemoveBlacklistEntryRequest(string? Reason);

public record BlacklistEntryResponse(
    string Id,
    string Kind,
    string Value,
    string Reason,
    string? Evidence,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? RemovedBy,
    DateTimeOffset? RemovedAtUtc,
    string? RemovalReason);

/// <summary>Values to check against the blacklist. Each is normalized the way entries are; null values are skipped.</summary>
public record BlacklistCheck(
    string? Email = null,
    string? PhoneNumber = null,
    string? DeviceId = null,
    string? IdNumber = null,
    string? BankAccount = null);

/// <summary>Lets other modules refuse blacklisted people: Identity at sign-up, sign-in and session renewal; payouts later.</summary>
public interface IBlacklist
{
    Task<bool> IsBlacklistedAsync(BlacklistCheck check, CancellationToken ct = default);
}

/// <summary>Due diligence state other modules act on: rider dispatch (T19) and later order and payout limits.</summary>
public interface IDueDiligence
{
    /// <summary>None, Basic or Verified.</summary>
    Task<string> GetLevelAsync(string userId, CancellationToken ct = default);

    /// <summary>True when the rider has at least one Verified guarantor.</summary>
    Task<bool> CanRiderGoOnlineAsync(string userId, CancellationToken ct = default);
}

public record SaveCustomerKycRequest(string? IdType, string? IdNumber);

public record CustomerKycDocumentUploadRequest(string? Type, string? ContentType);

public record CustomerKycDocumentUploadResponse(
    string DocumentId,
    string Type,
    string UploadUrl,
    DateTimeOffset ExpiresAtUtc);

public record CustomerKycDocumentResponse(
    string DocumentId,
    string Type,
    string ContentType,
    DateTimeOffset UploadedAtUtc,
    string? DownloadUrl);

public record CustomerKycResponse(
    string KycId,
    string UserId,
    string IdType,
    string IdNumber,
    string Status,
    string? RejectionReason,
    IReadOnlyList<CustomerKycDocumentResponse> Documents,
    IReadOnlyList<string> MissingDocuments,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record AdminCustomerKycSummaryResponse(
    string KycId,
    string UserId,
    string UserEmail,
    string? UserPhone,
    string IdType,
    string Status,
    int DocumentCount,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc);

public record AdminCustomerKycResponse(
    string KycId,
    string UserId,
    string IdType,
    string IdNumber,
    string Status,
    string? RejectionReason,
    IReadOnlyList<CustomerKycDocumentResponse> Documents,
    IReadOnlyList<string> MissingDocuments,
    DateTimeOffset? SubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    string UserEmail,
    string? UserPhone,
    string? ReviewNotes,
    string? ReviewedBy);

public record VerifyCustomerKycRequest(string? Notes);

public record RejectCustomerKycRequest(string? Reason, string? Notes);

public record RequestKycConfirmationUploadRequest(
    string? SubjectType,
    string? SubjectId,
    string? ContentType,
    string? FileName,
    string? Note);

public record KycConfirmationUploadResponse(
    string AttachmentId,
    string UploadUrl,
    DateTimeOffset ExpiresAtUtc);

public record KycConfirmationAttachmentResponse(
    string AttachmentId,
    string SubjectType,
    string SubjectId,
    string FileName,
    string ContentType,
    string? Note,
    string UploadedBy,
    DateTimeOffset UploadedAtUtc,
    string? DownloadUrl);
