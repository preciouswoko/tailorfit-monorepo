using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// Signs in by email or by phone number. Unknown accounts and wrong passwords look the same (401). A Customer, Tailor
/// or Rider signing in from a new device or country (after their first device) gets an emailed code instead of a
/// session. Every attempt on a real account is geo-tagged; the owner is alerted about new devices, new countries and
/// repeated failures.
/// </summary>
public sealed class LoginUser(
    IUserRepository users,
    IPasswordHasher hasher,
    SessionIssuer sessions,
    AccountActivity activity,
    LoginChallenges challenges,
    IBlacklist blacklist,
    AccountSecurityOptions options,
    ILogger<LoginUser> logger)
{
    public async Task<Result<LoginOutcome>> HandleAsync(LoginRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        var user = await FindAsync(request, ct);
        if (user is null || string.IsNullOrEmpty(request.Password) || !hasher.Verify(user, request.Password))
        {
            if (user is not null) await activity.TrackFailedSignInAsync(user, origin, ct);
            return Error.Unauthorized(Messages.InvalidCredentials);
        }

        if (user.IsSuspended)
            return Error.Forbidden(Messages.Deactivated);

        // Only after the password matched, so the 403 can't be used to learn whether an email is blacklisted.
        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(user.Email, user.PhoneNumber, origin.DeviceId), ct))
            return Error.Forbidden(Messages.Blacklisted);

        var assessment = await activity.AssessAsync(user, origin, ct);
        if (assessment.IsRisky && user.Role != Roles.Admin)
        {
            if (challenges.CanSend)
            {
                var challenge = await challenges.TryIssueAsync(user, assessment.DeviceKey, ct);
                if (challenge is not null)
                {
                    activity.TrackChallenge(user, origin, assessment);
                    await users.SaveChangesAsync(ct);
                    return new LoginOutcome(null, challenge);
                }

                if (!options.AllowSignInWhenCodeEmailFails)
                {
                    logger.LogWarning("Risky sign-in refused because the sign-in code could not be emailed.");
                    return Error.Unavailable(Messages.CodeNotSent);
                }

                logger.LogWarning("Risky sign-in allowed without a code: the email failed and SIGN_IN_ALLOW_WHEN_CODE_EMAIL_FAILS is on.");
            }
            else
            {
                logger.LogWarning("Risky sign-in allowed without a code because email delivery is not configured.");
            }
        }

        await activity.TrackSignInAsync(user, origin, assessment, ct);
        return new LoginOutcome(await sessions.StartAsync(user, assessment.DeviceKey, ct), null);
    }

    private Task<User?> FindAsync(LoginRequest request, CancellationToken ct)
    {
        if (!string.IsNullOrWhiteSpace(request.Email))
            return users.FindByEmailAsync(User.NormalizeEmail(request.Email), ct);

        var phone = PhoneNumber.Normalize(request.PhoneNumber);
        return phone is null ? Task.FromResult<User?>(null) : users.FindByPhoneAsync(phone, ct);
    }
}
