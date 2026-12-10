using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Identity.Domain;

/// <summary>The legal documents users accept, and which roles must accept each one.</summary>
public static class LegalDocumentKinds
{
    public const string TermsOfUse = "TermsOfUse";
    public const string PrivacyPolicy = "PrivacyPolicy";
    public const string TailorAgreement = "TailorAgreement";
    public const string RiderAgreement = "RiderAgreement";

    /// <summary>
    /// Tailors and riders agree to pay for a customer's fabric that is damaged or lost through their fault. Admins
    /// invoice them under it, so the acceptance (version and time) is the record that they agreed.
    /// </summary>
    public const string FabricLiability = "FabricLiability";

    public static readonly IReadOnlyList<string> All = [TermsOfUse, PrivacyPolicy, TailorAgreement, RiderAgreement, FabricLiability];

    public static string? Match(string? kind) =>
        All.FirstOrDefault(k => string.Equals(k, kind, StringComparison.OrdinalIgnoreCase));

    /// <summary>Kinds the role must accept. Admins accept nothing here: they are staff, bound by their contract.</summary>
    public static IReadOnlyList<string> RequiredFor(string role) => role switch
    {
        Roles.Customer => [TermsOfUse, PrivacyPolicy],
        Roles.Tailor => [TermsOfUse, PrivacyPolicy, TailorAgreement, FabricLiability],
        Roles.Rider => [TermsOfUse, PrivacyPolicy, RiderAgreement, FabricLiability],
        _ => []
    };
}

/// <summary>
/// One published version of a legal document. Never edited: a change is a new version, and the newest version of
/// each kind is the current one. Users whose role needs it must accept the current version.
/// </summary>
public sealed class LegalDocument
{
    public const int MaxVersionLength = 40;
    public const int MaxTitleLength = 200;
    public const int MaxBodyLength = 200_000;
    public const int MaxChangeSummaryLength = 1000;

    private LegalDocument() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string Kind { get; private set; } = string.Empty;
    public string Version { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public string? ChangeSummary { get; private set; }
    public bool IsPlaceholder { get; private set; }
    public DateTimeOffset PublishedAtUtc { get; private set; }
    public string PublishedBy { get; private set; } = string.Empty;

    /// <summary>Returns null and an error message when a field is missing or too long.</summary>
    public static (LegalDocument? Document, string? Error) Publish(
        string? kind, string? version, string? title, string? body, string? changeSummary,
        string publishedBy, DateTimeOffset now, bool isPlaceholder = false)
    {
        var matched = LegalDocumentKinds.Match(kind);
        if (matched is null)
            return (null, $"Kind must be one of {string.Join(", ", LegalDocumentKinds.All)}.");
        if (string.IsNullOrWhiteSpace(version) || version.Trim().Length > MaxVersionLength)
            return (null, $"Version is required (max {MaxVersionLength} characters).");
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitleLength)
            return (null, $"Title is required (max {MaxTitleLength} characters).");
        if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBodyLength)
            return (null, $"Body is required (max {MaxBodyLength} characters).");
        if (changeSummary?.Length > MaxChangeSummaryLength)
            return (null, $"Change summary is too long (max {MaxChangeSummaryLength} characters).");

        return (new LegalDocument
        {
            Kind = matched,
            Version = version.Trim(),
            Title = title.Trim(),
            Body = body,
            ChangeSummary = string.IsNullOrWhiteSpace(changeSummary) ? null : changeSummary.Trim(),
            IsPlaceholder = isPlaceholder,
            PublishedAtUtc = now,
            PublishedBy = publishedBy
        }, null);
    }
}

/// <summary>
/// A user's acceptance of one document version, with where it came from. Append-only: it is the record that the
/// user agreed, so it is never edited or removed while the account exists.
/// </summary>
public sealed class TermsAcceptance
{
    public const int MaxUserAgentLength = 512;

    private TermsAcceptance() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string DocumentId { get; private set; } = string.Empty;
    public string Kind { get; private set; } = string.Empty;
    public string Version { get; private set; } = string.Empty;
    public DateTimeOffset AcceptedAtUtc { get; private set; }
    public string? IpAddress { get; private set; }
    public string? UserAgent { get; private set; }

    public static TermsAcceptance Record(string userId, LegalDocument document, ClientOrigin origin, DateTimeOffset now) => new()
    {
        UserId = userId,
        DocumentId = document.Id,
        Kind = document.Kind,
        Version = document.Version,
        AcceptedAtUtc = now,
        IpAddress = origin.IpAddress,
        UserAgent = origin.UserAgent is { Length: > MaxUserAgentLength } ua ? ua[..MaxUserAgentLength] : origin.UserAgent
    };
}
