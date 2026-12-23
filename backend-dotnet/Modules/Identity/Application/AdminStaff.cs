using System.Net.Mail;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

internal static class AdminStaffMapper
{
    public static AdminStaffMember ToDto(User user)
    {
        var effective = AdminPermissions.ResolveEffective(user.AdminPermissions);
        var isSuper = AdminPermissions.IsSuperAdmin(user.AdminPermissions);
        return new AdminStaffMember(
            user.Id,
            user.Email,
            user.FullName,
            user.PhoneNumber,
            user.JobTitle,
            user.Department,
            isSuper ? [AdminPermissions.SuperAdmin] : effective,
            isSuper,
            user.IsSuspended,
            user.SuspendedAtUtc,
            user.MustChangePassword,
            user.LastActiveAtUtc,
            user.CreatedAtUtc);
    }

    public static IReadOnlyList<AdminPermissionInfo> Catalog() =>
        AdminPermissions.Catalog
            .Select(p => new AdminPermissionInfo(p.Key, p.Label, p.Description))
            .ToArray();
}

/// <summary>Lists all TailorFit admin staff accounts and the available RBAC permissions.</summary>
public sealed class ListAdminStaff(IUserRepository users)
{
    public async Task<Result<AdminStaffListResponse>> HandleAsync(CancellationToken ct = default)
    {
        var admins = await users.ListByRoleAsync(Roles.Admin, ct);
        return new AdminStaffListResponse(
            admins.Select(AdminStaffMapper.ToDto).ToList(),
            AdminStaffMapper.Catalog());
    }
}

/// <summary>Creates a new Admin staff account with assigned RBAC permissions. Super Admin only.</summary>
public sealed class CreateAdminStaff(
    IUserRepository users,
    IPasswordHasher hasher,
    IAuditLog audit)
{
    public async Task<Result<AdminStaffMember>> HandleAsync(
        string actorUserId,
        CreateAdminStaffRequest request,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || !IsValidEmail(request.Email))
            return Error.Validation("A valid email address is required.");

        if (!User.IsValidFullName(request.FullName))
            return Error.Validation($"Full name is required (max {User.MaxFullNameLength} characters).");

        if (!User.IsValidJobTitle(request.JobTitle))
            return Error.Validation($"Job title must be at most {User.MaxJobTitleLength} characters.");

        if (!User.IsValidDepartment(request.Department))
            return Error.Validation($"Department must be at most {User.MaxDepartmentLength} characters.");

        if ((request.TemporaryPassword?.Length ?? 0) < RegisterUser.MinPasswordLength)
            return Error.Validation($"Temporary password must be at least {RegisterUser.MinPasswordLength} characters.");

        var normalizedPerms = AdminPermissions.NormalizeForStorage(request.Permissions);
        if (normalizedPerms is null)
            return Error.Validation("Select at least one valid permission.");

        var normalizedEmail = User.NormalizeEmail(request.Email);
        if (await users.EmailExistsAsync(normalizedEmail, ct))
            return Error.Conflict("An account with this email address already exists.");

        string? normalizedPhone = null;
        if (!string.IsNullOrWhiteSpace(request.PhoneNumber))
        {
            normalizedPhone = PhoneNumber.Normalize(request.PhoneNumber);
            if (normalizedPhone is null)
                return Error.Validation(Messages.InvalidPhone);
            if (await users.PhoneExistsAsync(normalizedPhone, null, ct))
                return Error.Conflict(Messages.PhoneTaken);
        }

        var user = User.Create(normalizedEmail, request.FullName, Roles.Admin, normalizedPhone);
        user.ChangeJobTitle(request.JobTitle);
        user.ChangeDepartment(request.Department);
        user.SetAdminPermissions(normalizedPerms);
        user.SetPasswordHash(hasher.Hash(user, request.TemporaryPassword!));
        user.RequirePasswordChange();

        await users.AddAsync(user, ct);
        await audit.RecordAsync(
            actorUserId,
            AuditActions.AdminStaffCreated,
            AuditSubjectTypes.User,
            user.Id,
            $"permissions={normalizedPerms}",
            ct);

        return AdminStaffMapper.ToDto(user);
    }

    private static bool IsValidEmail(string email)
    {
        try
        {
            var trimmed = email.Trim();
            var addr = new MailAddress(trimmed);
            return addr.Address.Equals(trimmed, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}

/// <summary>Updates an admin staff member's profile details or assigned permissions. Super Admin only.</summary>
public sealed class UpdateAdminStaff(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminStaffMember>> HandleAsync(
        string actorUserId,
        string targetUserId,
        UpdateAdminStaffRequest request,
        CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(targetUserId, ct);
        if (user is null || user.Role != Roles.Admin || user.IsDeleted)
            return Error.NotFound("Admin staff account not found.");

        if (request.FullName is not null)
        {
            if (!User.IsValidFullName(request.FullName))
                return Error.Validation($"Full name is required (max {User.MaxFullNameLength} characters).");
            user.Rename(request.FullName);
        }

        if (request.PhoneNumber is not null)
        {
            if (request.PhoneNumber.Trim().Length == 0)
            {
                user.ChangePhoneNumber(null);
            }
            else
            {
                var phone = PhoneNumber.Normalize(request.PhoneNumber);
                if (phone is null) return Error.Validation(Messages.InvalidPhone);
                if (await users.PhoneExistsAsync(phone, exceptUserId: user.Id, ct))
                    return Error.Conflict(Messages.PhoneTaken);
                user.ChangePhoneNumber(phone);
            }
        }

        if (request.JobTitle is not null)
        {
            if (!User.IsValidJobTitle(request.JobTitle))
                return Error.Validation($"Job title must be at most {User.MaxJobTitleLength} characters.");
            user.ChangeJobTitle(request.JobTitle);
        }

        if (request.Department is not null)
        {
            if (!User.IsValidDepartment(request.Department))
                return Error.Validation($"Department must be at most {User.MaxDepartmentLength} characters.");
            user.ChangeDepartment(request.Department);
        }

        var permissionsChanged = false;
        if (request.Permissions is not null)
        {
            var normalizedPerms = AdminPermissions.NormalizeForStorage(request.Permissions);
            if (normalizedPerms is null)
                return Error.Validation("Select at least one valid permission.");

            var wasSuper = AdminPermissions.IsSuperAdmin(user.AdminPermissions);
            var willBeSuper = AdminPermissions.IsSuperAdmin(normalizedPerms);
            if (wasSuper && !willBeSuper)
            {
                var allAdmins = await users.ListByRoleAsync(Roles.Admin, ct);
                var otherActiveSupers = allAdmins.Count(a =>
                    a.Id != user.Id && !a.IsSuspended && AdminPermissions.IsSuperAdmin(a.AdminPermissions));
                if (otherActiveSupers == 0)
                    return Error.Validation("Cannot remove Super Admin from the last active Super Admin.");
            }

            if (!string.Equals(user.AdminPermissions, normalizedPerms, StringComparison.Ordinal))
            {
                user.SetAdminPermissions(normalizedPerms);
                permissionsChanged = true;
            }
        }

        await users.SaveChangesAsync(ct);

        if (permissionsChanged)
            await refreshTokens.RevokeAllForUserAsync(user.Id, clock.GetUtcNow(), ct);

        await audit.RecordAsync(
            actorUserId,
            AuditActions.AdminStaffUpdated,
            AuditSubjectTypes.User,
            user.Id,
            permissionsChanged ? $"permissions={user.AdminPermissions}" : "profile updated",
            ct);

        return AdminStaffMapper.ToDto(user);
    }
}

/// <summary>Suspends or reactivates an admin staff member. Super Admin only.</summary>
public sealed class SetAdminStaffSuspension(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminStaffMember>> SuspendAsync(
        string actorUserId,
        string targetUserId,
        CancellationToken ct = default)
    {
        if (actorUserId == targetUserId)
            return Error.Validation("You cannot suspend your own account.");

        var user = await users.FindByIdAsync(targetUserId, ct);
        if (user is null || user.Role != Roles.Admin || user.IsDeleted)
            return Error.NotFound("Admin staff account not found.");

        if (!user.IsSuspended && AdminPermissions.IsSuperAdmin(user.AdminPermissions))
        {
            var allAdmins = await users.ListByRoleAsync(Roles.Admin, ct);
            var otherActiveSupers = allAdmins.Count(a =>
                a.Id != user.Id && !a.IsSuspended && AdminPermissions.IsSuperAdmin(a.AdminPermissions));
            if (otherActiveSupers == 0)
                return Error.Validation("Cannot suspend the last active Super Admin.");
        }

        var now = clock.GetUtcNow();
        user.Suspend(now);
        await users.SaveChangesAsync(ct);
        await refreshTokens.RevokeAllForUserAsync(user.Id, now, ct);

        await audit.RecordAsync(
            actorUserId,
            AuditActions.AdminStaffSuspended,
            AuditSubjectTypes.User,
            user.Id,
            "Admin staff suspended",
            ct);

        return AdminStaffMapper.ToDto(user);
    }

    public async Task<Result<AdminStaffMember>> ReactivateAsync(
        string actorUserId,
        string targetUserId,
        CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(targetUserId, ct);
        if (user is null || user.Role != Roles.Admin || user.IsDeleted)
            return Error.NotFound("Admin staff account not found.");

        user.Reactivate();
        await users.SaveChangesAsync(ct);

        await audit.RecordAsync(
            actorUserId,
            AuditActions.AdminStaffReactivated,
            AuditSubjectTypes.User,
            user.Id,
            "Admin staff reactivated",
            ct);

        return AdminStaffMapper.ToDto(user);
    }
}

/// <summary>Sets a new temporary password for a staff admin and revokes their existing sessions. Super Admin only.</summary>
public sealed class ResetAdminStaffPassword(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher hasher,
    PasswordAttempts attempts,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminStaffMember>> HandleAsync(
        string actorUserId,
        string targetUserId,
        ResetAdminStaffPasswordRequest request,
        CancellationToken ct = default)
    {
        if ((request.TemporaryPassword?.Length ?? 0) < RegisterUser.MinPasswordLength)
            return Error.Validation($"Temporary password must be at least {RegisterUser.MinPasswordLength} characters.");

        var user = await users.FindByIdAsync(targetUserId, ct);
        if (user is null || user.Role != Roles.Admin || user.IsDeleted)
            return Error.NotFound("Admin staff account not found.");

        user.SetPasswordHash(hasher.Hash(user, request.TemporaryPassword!));
        user.RequirePasswordChange();
        await users.SaveChangesAsync(ct);
        await refreshTokens.RevokeAllForUserAsync(user.Id, clock.GetUtcNow(), ct);
        await attempts.ClearAsync(user.Id, ct);

        await audit.RecordAsync(
            actorUserId,
            AuditActions.AdminStaffPasswordReset,
            AuditSubjectTypes.User,
            user.Id,
            "Temporary password set by Super Admin",
            ct);

        return AdminStaffMapper.ToDto(user);
    }
}
