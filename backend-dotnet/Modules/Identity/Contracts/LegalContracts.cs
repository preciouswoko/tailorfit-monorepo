namespace TailorFit.Modules.Identity.Contracts;

/// <summary>Names one version of one legal document, as shown to the user.</summary>
public record TermsReference(string Kind, string Version);

public record LegalDocumentResponse(
    string Id,
    string Kind,
    string Version,
    string Title,
    string Body,
    string? ChangeSummary,
    DateTimeOffset PublishedAtUtc,
    bool IsPlaceholder);

public record AcceptedTermsResponse(string Kind, string Version, DateTimeOffset AcceptedAtUtc);

public record MyTermsStatusResponse(
    bool AllAccepted,
    IReadOnlyList<LegalDocumentResponse> Pending,
    IReadOnlyList<AcceptedTermsResponse> Accepted);

public record AcceptTermsRequest(IReadOnlyList<TermsReference>? Accepted);

public record PublishLegalDocumentRequest(string? Kind, string? Version, string? Title, string? Body, string? ChangeSummary);

public record TermsAcceptanceRecordResponse(
    string UserId,
    string Email,
    string Role,
    string Kind,
    string Version,
    DateTimeOffset AcceptedAtUtc,
    string? IpAddress,
    string? UserAgent);

/// <summary>Body of the 428 the terms gate returns.</summary>
public record TermsRequiredResponse(string Error, string Code, IReadOnlyList<TermsReference> Pending)
{
    public const string ErrorCode = "terms_acceptance_required";
}

/// <summary>When a user accepted a version of a legal document.</summary>
public record AgreementAcceptance(string Version, DateTimeOffset AcceptedAtUtc);

/// <summary>
/// Whether a tailor or rider accepted the Fabric Care and Liability Agreement (they pay for fabric damaged or lost
/// through their fault). Payments checks it before invoicing them for damaged fabric.
/// </summary>
public interface IFabricLiabilityAgreements
{
    /// <summary>The newest version they accepted, or null when they never accepted one.</summary>
    Task<AgreementAcceptance?> LatestAcceptanceAsync(string userId, CancellationToken ct = default);
}
