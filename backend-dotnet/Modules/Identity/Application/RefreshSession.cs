using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// Swaps a refresh token for a new access token and a new refresh token (rotation). A token that was already used
/// is treated as stolen: its whole family is revoked, which signs out every device that shared it.
/// </summary>
public sealed class RefreshSession(
    IRefreshTokenRepository refreshTokens,
    IUserRepository users,
    SessionIssuer sessions,
    TimeProvider clock)
{
    public async Task<Result<AuthResponse>> HandleAsync(RefreshSessionRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
            return Error.Unauthorized(Messages.InvalidSession);

        var now = clock.GetUtcNow();
        var current = await refreshTokens.FindByHashAsync(OpaqueToken.Hash(request.RefreshToken), ct);
        if (current is null || current.IsExpired(now))
            return Error.Unauthorized(Messages.InvalidSession);

        if (current.IsRevoked)
        {
            foreach (var sibling in await refreshTokens.ListActiveInFamilyAsync(current.FamilyId, ct))
                sibling.Revoke(now);
            await refreshTokens.TrySaveChangesAsync(ct); // a racing request may have revoked them already

            return Error.Unauthorized(Messages.InvalidSession);
        }

        var user = await users.FindByIdAsync(current.UserId, ct);
        if (user is null)
            return Error.Unauthorized(Messages.InvalidSession);

        var (token, hash) = OpaqueToken.Create();
        refreshTokens.Add(current.Rotate(hash, now));
        user.MarkActive(now); // saved with the rotation
        if (!await refreshTokens.TrySaveChangesAsync(ct))
            return Error.Unauthorized(Messages.InvalidSession);

        return sessions.Respond(user, token);
    }
}
