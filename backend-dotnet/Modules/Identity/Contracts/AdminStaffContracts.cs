namespace TailorFit.Modules.Identity.Contracts;

public sealed record AdminPermissionInfo(string Key, string Label, string Description);

public sealed record AdminStaffMember(
    string UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    string? JobTitle,
    string? Department,
    IReadOnlyList<string> Permissions,
    bool IsSuperAdmin,
    bool IsSuspended,
    DateTimeOffset? SuspendedAtUtc,
    bool MustChangePassword,
    DateTimeOffset? LastActiveAtUtc,
    DateTimeOffset CreatedAtUtc);

public sealed record AdminStaffListResponse(
    IReadOnlyList<AdminStaffMember> Items,
    IReadOnlyList<AdminPermissionInfo> AvailablePermissions);

public sealed record CreateAdminStaffRequest(
    string Email,
    string FullName,
    string? PhoneNumber,
    string? JobTitle,
    string? Department,
    string TemporaryPassword,
    IReadOnlyList<string> Permissions);

public sealed record UpdateAdminStaffRequest(
    string? FullName,
    string? PhoneNumber,
    string? JobTitle,
    string? Department,
    IReadOnlyList<string>? Permissions);

public sealed record ResetAdminStaffPasswordRequest(string TemporaryPassword);

/// <summary>403 body while an admin still uses a temporary password.</summary>
public sealed record PasswordChangeRequiredResponse(string Error, string Code)
{
    public const string ErrorCode = "password_change_required";
}
