using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// Emails a single-use reset link valid for 30 minutes. The response never says whether the email has an account.
/// Requesting a new link cancels any earlier unused ones.
/// </summary>
public sealed class RequestPasswordReset(
    IUserRepository users,
    IPasswordResetTokenRepository resetTokens,
    ITransactionalEmail email,
    PasswordResetOptions options,
    TimeProvider clock,
    ILogger<RequestPasswordReset> logger)
{
    public async Task HandleAsync(PasswordResetRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email)) return;

        if (string.IsNullOrWhiteSpace(options.LinkBaseUrl) || !email.IsConfigured)
        {
            logger.LogWarning("Password reset requested but PASSWORD_RESET_URL or email delivery is not configured.");
            return;
        }

        var user = await users.FindByEmailAsync(User.NormalizeEmail(request.Email), ct);
        if (user is null) return;

        var now = clock.GetUtcNow();
        foreach (var older in await resetTokens.ListUnusedForUserAsync(user.Id, ct))
            older.MarkUsed(now);

        var (token, hash) = OpaqueToken.Create();
        resetTokens.Add(PasswordResetToken.Issue(user.Id, hash, now));
        await resetTokens.SaveChangesAsync(ct);

        var link = $"{options.LinkBaseUrl.TrimEnd('/')}?token={Uri.EscapeDataString(token)}";
        await email.SendAsync(
            user.Email,
            "Reset your TailorFit password",
            $"Hello {user.FullName},\n\nUse this link within 30 minutes to choose a new password:\n{link}\n\n" +
            "If you did not ask for this, you can ignore this email. Your password has not changed.",
            ct);
    }
}

/// <summary>Sets a new password from a valid reset link, uses the link up, and signs out every existing session.</summary>
public sealed class ResetPassword(
    IPasswordResetTokenRepository resetTokens,
    IRefreshTokenRepository refreshTokens,
    IUserRepository users,
    IPasswordHasher hasher,
    PasswordAttempts attempts,
    TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(PasswordResetConfirmRequest request, CancellationToken ct = default)
    {
        if ((request.NewPassword?.Length ?? 0) < RegisterUser.MinPasswordLength)
            return Error.Validation("New password must be at least 8 characters.");

        if (string.IsNullOrWhiteSpace(request.Token))
            return Error.Validation(Messages.InvalidResetLink);

        var now = clock.GetUtcNow();
        var reset = await resetTokens.FindByHashAsync(OpaqueToken.Hash(request.Token), ct);
        if (reset is null || !reset.CanBeUsed(now))
            return Error.Validation(Messages.InvalidResetLink);

        var user = await users.FindByIdAsync(reset.UserId, ct);
        if (user is null)
            return Error.Validation(Messages.InvalidResetLink);

        reset.MarkUsed(now);
        user.SetPasswordHash(hasher.Hash(user, request.NewPassword!));
        user.ClearPasswordChangeRequirement();
        if (!await refreshTokens.TrySaveChangesAsync(ct))
            return Error.Validation(Messages.InvalidResetLink);

        await refreshTokens.RevokeAllForUserAsync(user.Id, now, ct);
        await attempts.ClearAsync(user.Id, ct);
        return true;
    }
}
