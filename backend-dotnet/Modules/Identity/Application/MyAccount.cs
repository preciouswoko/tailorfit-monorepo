using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>The caller's own profile, including the consents they currently hold.</summary>
public sealed class GetMyProfile(IUserRepository users, IConsentRepository consents, IObjectStorage? storage = null)
{
    public async Task<Result<UserProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        return await ProfileMapper.ToResponseAsync(user, consents, storage, ct);
    }
}

public sealed class UpdateMyProfile(
    IUserRepository users,
    IConsentRepository consents,
    IBlacklist blacklist,
    IProfileChangeLogRepository? changeLogs = null,
    IObjectStorage? storage = null,
    TimeProvider? clock = null)
{
    public async Task<Result<UserProfileResponse>> HandleAsync(string userId, UpdateProfileRequest request, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(user.Email, user.PhoneNumber), ct))
            return Error.Forbidden(Messages.Blacklisted);

        var now = (clock ?? TimeProvider.System).GetUtcNow();
        var changes = new List<ProfileChangeLog>();

        if (request.FullName is not null)
        {
            if (!User.IsValidFullName(request.FullName))
                return Error.Validation($"Full name is required (max {User.MaxFullNameLength} characters).");
            var previous = user.FullName;
            var next = request.FullName.Trim();
            if (!string.Equals(previous, next, StringComparison.Ordinal))
            {
                user.Rename(next);
                changes.Add(ProfileChangeLog.Record(user.Id, user.Id, ProfileChangeLog.FieldNames.FullName, previous, next, now));
            }
        }

        if (request.PhoneNumber is not null)
        {
            var previous = user.PhoneNumber;
            if (request.PhoneNumber.Trim().Length == 0)
            {
                if (previous is not null)
                {
                    user.ChangePhoneNumber(null);
                    changes.Add(ProfileChangeLog.Record(user.Id, user.Id, ProfileChangeLog.FieldNames.PhoneNumber, previous, null, now));
                }
            }
            else
            {
                var phone = PhoneNumber.Normalize(request.PhoneNumber);
                if (phone is null) return Error.Validation(Messages.InvalidPhone);
                if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(PhoneNumber: phone), ct))
                    return Error.Forbidden(Messages.Blacklisted);
                if (await users.PhoneExistsAsync(phone, exceptUserId: user.Id, ct)) return Error.Conflict(Messages.PhoneTaken);
                if (!string.Equals(previous, phone, StringComparison.Ordinal))
                {
                    user.ChangePhoneNumber(phone);
                    changes.Add(ProfileChangeLog.Record(user.Id, user.Id, ProfileChangeLog.FieldNames.PhoneNumber, previous, phone, now));
                }
            }
        }

        if (request.Gender is not null)
        {
            if (!Genders.TryParse(request.Gender, out var next)) return Error.Validation(Genders.InvalidMessage);
            var previous = user.Gender;
            if (previous != next)
            {
                user.ChangeGender(next);
                changes.Add(ProfileChangeLog.Record(
                    user.Id, user.Id, ProfileChangeLog.FieldNames.Gender, previous?.ToString(), next?.ToString(), now));
            }
        }

        if (request.JobTitle is not null)
        {
            if (!User.IsValidJobTitle(request.JobTitle))
                return Error.Validation($"Job title must be at most {User.MaxJobTitleLength} characters.");
            var previous = user.JobTitle;
            var next = string.IsNullOrWhiteSpace(request.JobTitle) ? null : request.JobTitle.Trim();
            if (!string.Equals(previous, next, StringComparison.Ordinal))
            {
                user.ChangeJobTitle(next);
                changes.Add(ProfileChangeLog.Record(user.Id, user.Id, ProfileChangeLog.FieldNames.JobTitle, previous, next, now));
            }
        }

        if (request.Department is not null)
        {
            if (!User.IsValidDepartment(request.Department))
                return Error.Validation($"Department must be at most {User.MaxDepartmentLength} characters.");
            var previous = user.Department;
            var next = string.IsNullOrWhiteSpace(request.Department) ? null : request.Department.Trim();
            if (!string.Equals(previous, next, StringComparison.Ordinal))
            {
                user.ChangeDepartment(next);
                changes.Add(ProfileChangeLog.Record(user.Id, user.Id, ProfileChangeLog.FieldNames.Department, previous, next, now));
            }
        }

        if (changes.Count > 0)
        {
            user.RecordProfileUpdate(now);
            changeLogs?.AddRange(changes);
            await users.SaveChangesAsync(ct);
        }

        return await ProfileMapper.ToResponseAsync(user, consents, storage, ct);
    }
}

/// <summary>Issues a pre-signed R2 upload URL for the signed-in user's profile photo and logs the update.</summary>
public sealed class RequestProfilePhotoUpload(
    IUserRepository users,
    IBlacklist blacklist,
    IObjectStorage storage,
    IProfileChangeLogRepository changeLogs,
    TimeProvider clock,
    ILogger<RequestProfilePhotoUpload> logger)
{
    private const int UploadUrlMinutes = 15;

    public async Task<Result<ProfilePhotoUploadResponse>> HandleAsync(
        string userId, ProfilePhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!User.AllowedProfilePhotoContentTypes.TryGetValue(contentType, out var ext))
            return Error.Validation($"contentType must be one of {string.Join(", ", User.AllowedProfilePhotoContentTypes.Keys)}.");

        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(user.Email, user.PhoneNumber), ct))
            return Error.Forbidden(Messages.Blacklisted);

        if (!storage.IsConfigured)
            return Error.Unavailable("Photo storage is not configured.");

        var now = clock.GetUtcNow();
        var previousKey = user.ProfilePhotoObjectKey;
        var newKey = $"profiles/{user.Id}/{Guid.NewGuid():N}.{ext}";

        user.SetProfilePhoto(newKey);
        user.RecordProfileUpdate(now);
        changeLogs.AddRange([
            ProfileChangeLog.Record(
                user.Id,
                user.Id,
                ProfileChangeLog.FieldNames.ProfilePhoto,
                previousKey is null ? null : "Previous photo",
                "Updated photo",
                now)
        ]);
        await users.SaveChangesAsync(ct);

        if (!string.IsNullOrWhiteSpace(previousKey))
        {
            try { await storage.DeleteObjectsAsync([previousKey], ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The new photo is already recorded, so a leftover file must not fail the change.
                logger.LogWarning(ex, "Couldn't delete the replaced profile photo {ObjectKey}.", previousKey);
            }
        }

        var uploadUrl = storage.CreatePresignedPutUrl(newKey, contentType, UploadUrlMinutes);
        var photoUrl = ProfileMapper.PhotoUrl(newKey, storage);
        return new ProfilePhotoUploadResponse(newKey, uploadUrl, photoUrl, UploadUrlMinutes * 60);
    }
}

/// <summary>Removes the signed-in user's profile photo and logs the change.</summary>
public sealed class RemoveProfilePhoto(
    IUserRepository users,
    IConsentRepository consents,
    IObjectStorage storage,
    IProfileChangeLogRepository changeLogs,
    TimeProvider clock)
{
    public async Task<Result<UserProfileResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null) return Error.NotFound();

        var previousKey = user.ProfilePhotoObjectKey;
        if (!string.IsNullOrWhiteSpace(previousKey))
        {
            // The file goes first: if storage fails, the record stays and the user can try again.
            if (storage.IsConfigured) await storage.DeleteObjectsAsync([previousKey], ct);

            var now = clock.GetUtcNow();
            user.SetProfilePhoto(null);
            user.RecordProfileUpdate(now);
            changeLogs.AddRange([
                ProfileChangeLog.Record(
                    user.Id,
                    user.Id,
                    ProfileChangeLog.FieldNames.ProfilePhoto,
                    "Previous photo",
                    null,
                    now)
            ]);
            await users.SaveChangesAsync(ct);
        }

        return await ProfileMapper.ToResponseAsync(user, consents, storage, ct);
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
    private const int PhotoLinkMinutes = 60;

    public static string? PhotoUrl(string? objectKey, IObjectStorage? storage) =>
        !string.IsNullOrWhiteSpace(objectKey) && storage is { IsConfigured: true }
            ? storage.CreatePresignedGetUrl(objectKey, PhotoLinkMinutes)
            : null;

    public static async Task<UserProfileResponse> ToResponseAsync(
        User user, IConsentRepository consents, IObjectStorage? storage, CancellationToken ct)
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
            user.MustChangePassword,
            PhotoUrl(user.ProfilePhotoObjectKey, storage),
            user.ProfileUpdateCount,
            user.LastProfileUpdatedAtUtc,
            user.Gender?.ToString());
    }
}
