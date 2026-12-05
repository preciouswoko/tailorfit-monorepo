namespace TailorFit.Modules.Identity.Contracts;

/// <summary>A row in the admin user directory.</summary>
public sealed record AdminUserSummary(
    string UserId,
    string Email,
    string FullName,
    string Role,
    string? PhoneNumber,
    DateTimeOffset CreatedAtUtc);

/// <summary>The directory row plus every legal document version the user has accepted, newest first.</summary>
public sealed record AdminUserDetail(
    string UserId,
    string Email,
    string FullName,
    string Role,
    string? PhoneNumber,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<AcceptedTermsResponse> TermsAccepted);
