using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>The caller's own profile, including the consents they currently hold.</summary>
public sealed class GetMyProfile(IUserRepository users, IConsentRepository consents)
{
    public async Task<Result<UserProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        return await ProfileMapper.ToResponseAsync(user, consents, ct);
    }
}

public sealed class UpdateMyProfile(IUserRepository users, IConsentRepository consents, IBlacklist blacklist)
{
    public async Task<Result<UserProfileResponse>> HandleAsync(string userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(user.Email, user.PhoneNumber), ct))
            return Error.Forbidden(Messages.Blacklisted);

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
                if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(PhoneNumber: phone), ct))
                    return Error.Forbidden(Messages.Blacklisted);
                if (await users.PhoneExistsAsync(phone, exceptUserId: user.Id, ct)) return Error.Conflict(Messages.PhoneTaken);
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

        await users.SaveChangesAsync(ct);
        return await ProfileMapper.ToResponseAsync(user, consents, ct);
    }
}

/// <summary>Changes the signed-in user's password, signs out all other sessions, and issues fresh tokens for this session.</summary>
public sealed class ChangePassword(
    IUserRepository users,
    IRefreshTokenRepository refreshTokens,
    IPasswordHasher hasher,
    PasswordAttempts attempts,
    SessionIssuer sessions,
    IBlacklist blacklist,
    TimeProvider clock)
{
    public async Task<Result<AuthResponse>> HandleAsync(
        string userId,
        ChangePasswordRequest request,
        ClientOrigin origin,
        CancellationToken ct = default)
    {
        if (string.IsNullOrEmpty(request.CurrentPassword))
            return Error.Validation("Current password is required.");

        if ((request.NewPassword?.Length ?? 0) < RegisterUser.MinPasswordLength)
            return Error.Validation($"New password must be at least {RegisterUser.MinPasswordLength} characters.");

        if (request.NewPassword == request.CurrentPassword)
            return Error.Validation("New password must be different from your current password.");

        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        // This issues a fresh session, so it must refuse whoever sign-in and refresh refuse.
        if (user.IsSuspended)
            return Error.Forbidden(Messages.Deactivated);
        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(user.Email, user.PhoneNumber, origin.DeviceId), ct))
            return Error.Forbidden(Messages.Blacklisted);

        var attempt = await attempts.BeginAsync(user, origin, ct);
        if (attempt.Refusal is not null) return attempt.Refusal;
        if (!hasher.Verify(user, request.CurrentPassword))
            return Error.Validation("Current password is incorrect.");
        await attempts.SucceededAsync(attempt, ct);

        var now = clock.GetUtcNow();
        user.SetPasswordHash(hasher.Hash(user, request.NewPassword!));
        user.ClearPasswordChangeRequirement();
        await users.SaveChangesAsync(ct);

        await refreshTokens.RevokeAllForUserAsync(user.Id, now, ct);
        return await sessions.StartAsync(user, DeviceKeys.For(origin), ct);
    }
}

internal static class ProfileMapper
{
    public static async Task<UserProfileResponse> ToResponseAsync(User user, IConsentRepository consents, CancellationToken ct)
    {
        var active = await consents.ListActiveAsync(user.Id, ct);
        var permissions = user.Role == Roles.Admin
            ? AdminPermissions.ResolveEffective(user.AdminPermissions)
            : Array.Empty<string>();
        return new UserProfileResponse(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.PhoneNumber,
            user.CreatedAtUtc,
            active.Select(c => new ConsentResponse(c.Purpose, c.PolicyVersion, c.GrantedAtUtc)).ToList(),
            user.JobTitle,
            user.Department,
            permissions,
            user.MustChangePassword);
    }
}
