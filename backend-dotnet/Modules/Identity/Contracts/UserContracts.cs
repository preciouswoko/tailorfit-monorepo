namespace TailorFit.Modules.Identity.Contracts;

public record UserProfileResponse(
    string UserId,
    string Email,
    string FullName,
    string Role,
    string? PhoneNumber,
    DateTimeOffset CreatedAtUtc,
    IReadOnlyList<ConsentResponse> Consents,
    string? JobTitle = null,
    string? Department = null,
    IReadOnlyList<string>? AdminPermissions = null,
    bool MustChangePassword = false,
    string? ProfilePhotoUrl = null,
    int ProfileUpdateCount = 0,
    DateTimeOffset? LastProfileUpdatedAtUtc = null,
    string? Gender = null);

/// <summary>Fields left null are unchanged. Send an empty string to clear optional fields.</summary>
public record UpdateProfileRequest(
    string? FullName,
    string? PhoneNumber,
    string? JobTitle = null,
    string? Department = null,
    string? Gender = null);

public record ProfilePhotoUploadRequest(string ContentType);

public record ProfilePhotoUploadResponse(
    string ObjectKey,
    string UploadUrl,
    string? PhotoUrl,
    int ExpiresInSeconds);

public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record GrantConsentRequest(string Purpose, string PolicyVersion);

public record ConsentResponse(string Purpose, string PolicyVersion, DateTimeOffset GrantedAtUtc);
