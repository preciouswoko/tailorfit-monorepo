using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>Starts a new sign-in session: a short-lived access token plus a new refresh-token family.</summary>
public sealed class SessionIssuer(IAccessTokenIssuer accessTokens, IRefreshTokenRepository refreshTokens, TimeProvider clock)
{
    public async Task<AuthResponse> StartAsync(User user, CancellationToken ct = default)
    {
        var (token, hash) = OpaqueToken.Create();
        refreshTokens.Add(RefreshToken.StartFamily(user.Id, hash, clock.GetUtcNow()));
        await refreshTokens.SaveChangesAsync(ct);
        return Respond(user, token);
    }

    public AuthResponse Respond(User user, string refreshToken)
    {
        var access = accessTokens.Issue(user);
        return new AuthResponse(access.Token, user.Id, user.Email, user.Role, refreshToken, access.ExpiresAtUtc);
    }
}
