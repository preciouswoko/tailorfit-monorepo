namespace TailorFit.Modules.Compliance.Domain;

public enum CustomerIdType
{
    Nin,
    Bvn,
    Passport,
    DriversLicence,
    VotersCard
}

public enum CustomerKycStatus
{
    Draft,
    Pending,
    Verified,
    Rejected
}

public enum CustomerKycDocumentType
{
    IdDocument,
    Selfie
}

public static class CustomerKycRules
{
    public static readonly IReadOnlyList<CustomerKycDocumentType> Required = [CustomerKycDocumentType.IdDocument];

    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
        ["application/pdf"] = "pdf",
    };

    public static int MaxDocumentsOf(CustomerKycDocumentType type) => 1;
}

/// <summary>A private KYC file uploaded by a customer (ID photo/PDF or optional selfie). Never exposed publicly.</summary>
public sealed class CustomerKycDocument
{
    private CustomerKycDocument() { }

    public string Id { get; private set; } = ComplianceIds.New("CKD");
    public string CustomerKycId { get; private set; } = string.Empty;
    public CustomerKycDocumentType Type { get; private set; }
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static CustomerKycDocument Create(string kycId, CustomerKycDocumentType type, string contentType, DateTimeOffset now)
    {
        var doc = new CustomerKycDocument
        {
            CustomerKycId = kycId,
            Type = type,
            ContentType = contentType,
            CreatedAtUtc = now,
        };
        doc.ObjectKey = $"kyc/customers/{kycId}/{doc.Id}.{CustomerKycRules.AllowedContentTypes[contentType]}";
        return doc;
    }
}

/// <summary>
/// A customer's optional identity verification submission. Customers enter their ID type/number, upload an ID document
/// (and optional selfie), and submit for manual admin review. Editing details while Verified resets the record to Draft.
/// </summary>
public sealed class CustomerKyc
{
    public const int MaxNotesLength = 2000;
    public const int MaxReasonLength = 500;

    private readonly List<CustomerKycDocument> _documents = [];

    private CustomerKyc() { }

    public string Id { get; private set; } = ComplianceIds.New("CKY");
    public string UserId { get; private set; } = string.Empty;
    public CustomerIdType IdType { get; private set; }
    public string IdNumber { get; private set; } = string.Empty;
    public CustomerKycStatus Status { get; private set; } = CustomerKycStatus.Draft;
    public string? RejectionReason { get; private set; }
    public string? ReviewNotes { get; private set; }
    public string? ReviewedBy { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? SubmittedAtUtc { get; private set; }
    public DateTimeOffset? ReviewedAtUtc { get; private set; }

    public IReadOnlyList<CustomerKycDocument> Documents => _documents;

    public bool CanEditDetails => Status is CustomerKycStatus.Draft or CustomerKycStatus.Rejected or CustomerKycStatus.Verified;
    public bool CanEditDocuments => Status is CustomerKycStatus.Draft or CustomerKycStatus.Rejected;
    public bool IsAwaitingReview => Status == CustomerKycStatus.Pending;
    public bool CanReject => Status is CustomerKycStatus.Pending or CustomerKycStatus.Verified;

    public static (CustomerIdType? IdType, string? IdNumber, string? Error) ValidateDetails(string? idType, string? idNumber)
    {
        var parsedType = Enum.GetValues<CustomerIdType>()
            .Select(t => (CustomerIdType?)t)
            .FirstOrDefault(t => string.Equals(t.ToString(), idType?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (parsedType is null)
            return (null, null, $"idType must be one of {string.Join(", ", Enum.GetNames<CustomerIdType>())}.");

        var normalizedId = ComplianceValues.IdNumber(idNumber);
        if (normalizedId is null)
            return (null, null, $"idNumber must be 4 to {ComplianceValues.MaxIdNumberLength} letters or digits.");

        return (parsedType.Value, normalizedId, null);
    }

    public static bool IsValidNotes(string? notes) => notes is null || notes.Length <= MaxNotesLength;

    public static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength;

    public static CustomerKyc Create(string userId, CustomerIdType idType, string idNumber, DateTimeOffset now) => new()
    {
        UserId = userId,
        IdType = idType,
        IdNumber = idNumber,
        Status = CustomerKycStatus.Draft,
        CreatedAtUtc = now,
        UpdatedAtUtc = now,
    };

    /// <summary>Updates ID details. Changing details while Verified resets the submission to Draft for fresh review.</summary>
    public bool UpdateDetails(CustomerIdType idType, string idNumber, DateTimeOffset now)
    {
        if (!CanEditDetails) throw new InvalidOperationException($"KYC details are locked while {Status}.");

        var wasVerified = Status == CustomerKycStatus.Verified;
        IdType = idType;
        IdNumber = idNumber;
        UpdatedAtUtc = now;

        if (wasVerified)
        {
            Status = CustomerKycStatus.Draft;
            RejectionReason = null;
            ReviewNotes = null;
            ReviewedBy = null;
            ReviewedAtUtc = null;
            SubmittedAtUtc = null;
        }

        return wasVerified;
    }

    public bool HasRoomFor(CustomerKycDocumentType type) =>
        _documents.Count(d => d.Type == type) < CustomerKycRules.MaxDocumentsOf(type);

    public CustomerKycDocument AddDocument(CustomerKycDocumentType type, string contentType, DateTimeOffset now)
    {
        if (!CanEditDocuments) throw new InvalidOperationException($"Documents are locked while {Status}.");
        if (!HasRoomFor(type)) throw new InvalidOperationException($"At most {CustomerKycRules.MaxDocumentsOf(type)} {type} document is allowed.");

        var doc = CustomerKycDocument.Create(Id, type, contentType, now);
        _documents.Add(doc);
        UpdatedAtUtc = now;
        return doc;
    }

    public CustomerKycDocument? RemoveDocument(string documentId, DateTimeOffset now)
    {
        if (!CanEditDocuments) throw new InvalidOperationException($"Documents are locked while {Status}.");

        var doc = _documents.FirstOrDefault(d => d.Id == documentId);
        if (doc is null) return null;

        _documents.Remove(doc);
        UpdatedAtUtc = now;
        return doc;
    }

    public IReadOnlyList<CustomerKycDocumentType> MissingDocuments() =>
        CustomerKycRules.Required.Where(type => _documents.All(d => d.Type != type)).ToList();

    public void SubmitForVerification(DateTimeOffset now)
    {
        if (!CanEditDocuments) throw new InvalidOperationException($"Cannot submit while {Status}.");
        if (MissingDocuments().Count > 0) throw new InvalidOperationException("Required KYC documents are missing.");

        Status = CustomerKycStatus.Pending;
        RejectionReason = null;
        SubmittedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Verify(string adminUserId, string? notes, DateTimeOffset now)
    {
        if (!IsAwaitingReview) throw new InvalidOperationException($"Only a Pending submission can be verified, not {Status}.");

        Status = CustomerKycStatus.Verified;
        RejectionReason = null;
        ReviewNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ReviewedBy = adminUserId;
        ReviewedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Reject(string adminUserId, string reason, string? notes, DateTimeOffset now)
    {
        if (!CanReject) throw new InvalidOperationException($"Only a Pending or Verified submission can be rejected, not {Status}.");
        if (!IsValidReason(reason)) throw new ArgumentException("A rejection needs a reason.", nameof(reason));

        Status = CustomerKycStatus.Rejected;
        RejectionReason = reason.Trim();
        ReviewNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        ReviewedBy = adminUserId;
        ReviewedAtUtc = now;
        UpdatedAtUtc = now;
    }
}

internal static class ComplianceIds
{
    public static string New(string prefix) => $"{prefix}-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
}
