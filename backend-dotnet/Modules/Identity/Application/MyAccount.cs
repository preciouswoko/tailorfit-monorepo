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

        await users.SaveChangesAsync(ct);
        return await ProfileMapper.ToResponseAsync(user, consents, ct);
    }
}

internal static class ProfileMapper
{
    public static async Task<UserProfileResponse> ToResponseAsync(User user, IConsentRepository consents, CancellationToken ct)
    {
        var active = await consents.ListActiveAsync(user.Id, ct);
        return new UserProfileResponse(
            user.Id,
            user.Email,
            user.FullName,
            user.Role,
            user.PhoneNumber,
            user.CreatedAtUtc,
            active.Select(c => new ConsentResponse(c.Purpose, c.PolicyVersion, c.GrantedAtUtc)).ToList());
    }
}
