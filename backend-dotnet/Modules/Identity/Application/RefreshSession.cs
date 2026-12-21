using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// Swaps a refresh token for a new access token and a new refresh token (rotation). A token that was already used
/// is treated as stolen: its whole family is revoked, which signs out every device that shared it. A blacklisted
/// account or device gets 403 and its session ends, so blacklisting takes effect within one access-token lifetime.
/// </summary>
public sealed class RefreshSession(
    IRefreshTokenRepository refreshTokens,
    IUserRepository users,
    SessionIssuer sessions,
    IBlacklist blacklist,
    TimeProvider clock)
{
    public async Task<Result<AuthResponse>> HandleAsync(
        RefreshSessionRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Error.Unauthorized(Messages.InvalidSession);

        var now = clock.GetUtcNow();
        var current = await refreshTokens.FindByHashAsync(OpaqueToken.Hash(request.RefreshToken), ct);
        if (current is null || current.IsExpired(now))
            return Error.Unauthorized(Messages.InvalidSession);

        if (current.IsRevoked)
        {
            await RevokeFamilyAsync(current.FamilyId, now, ct);
            return Error.Unauthorized(Messages.InvalidSession);
        }

        var user = await users.FindByIdAsync(current.UserId, ct);
        if (user is null)
            return Error.Unauthorized(Messages.InvalidSession);

        if (user.IsSuspended)
        {
            await RevokeFamilyAsync(current.FamilyId, now, ct);
            return Error.Forbidden("This account has been deactivated. Contact a TailorFit Super Admin.");
        }

        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(user.Email, user.PhoneNumber, origin.DeviceId), ct))
        {
            await RevokeFamilyAsync(current.FamilyId, now, ct);
            return Error.Forbidden(Messages.Blacklisted);
        }

        var (token, hash) = OpaqueToken.Create();
        refreshTokens.Add(current.Rotate(hash, now));
        user.MarkActive(now); // saved with the rotation
        if (!await refreshTokens.TrySaveChangesAsync(ct))
            return Error.Unauthorized(Messages.InvalidSession);

        return sessions.Respond(user, token);
    }

    private Task RevokeFamilyAsync(string familyId, DateTimeOffset now, CancellationToken ct) =>
        refreshTokens.RevokeFamilyAsync(familyId, now, ct);
}
