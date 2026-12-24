namespace TailorFit.Modules.Identity.Contracts;

/// <summary>One recorded field change on a user's profile.</summary>
public sealed record AdminProfileChangeResponse(
    string Id,
    string FieldName,
    string? OldValue,
    string? NewValue,
    string ChangedByUserId,
    DateTimeOffset ChangedAtUtc);

/// <summary>A row in the admin user directory.</summary>
public sealed record AdminUserSummary(
    string UserId,
    string Email,
    string FullName,
    string Role,
    string? PhoneNumber,
    DateTimeOffset CreatedAtUtc,
    string? ProfilePhotoUrl = null,
    int ProfileUpdateCount = 0,
    DateTimeOffset? LastProfileUpdatedAtUtc = null,
    string? Gender = null);

/// <summary>The directory row plus legal acceptances and profile update history, newest first.</summary>
public sealed record AdminUserDetail(
    string UserId,
    string Email,
    string FullName,
    string Role,
    string? PhoneNumber,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<AcceptedTermsResponse> TermsAccepted,
    string? ProfilePhotoUrl = null,
    int ProfileUpdateCount = 0,
    DateTimeOffset? LastProfileUpdatedAtUtc = null,
    IReadOnlyList<AdminProfileChangeResponse>? ProfileChanges = null,
    string? Gender = null);
