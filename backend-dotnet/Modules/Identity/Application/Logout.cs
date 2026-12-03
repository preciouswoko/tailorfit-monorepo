using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Application;

/// <summary>Ends the caller's session on this device by revoking the refresh token's family. Always succeeds.</summary>
public sealed class Logout(IRefreshTokenRepository refreshTokens, TimeProvider clock)
{
    public async Task HandleAsync(string userId, LogoutRequest request, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken)) return;

        var token = await refreshTokens.FindByHashAsync(OpaqueToken.Hash(request.RefreshToken), ct);
        if (token is null || token.UserId != userId) return;

        var now = clock.GetUtcNow();
        foreach (var sibling in await refreshTokens.ListActiveInFamilyAsync(token.FamilyId, ct))
            sibling.Revoke(now);
        await refreshTokens.TrySaveChangesAsync(ct); // a racing refresh or logout may have revoked them already
    }
}
