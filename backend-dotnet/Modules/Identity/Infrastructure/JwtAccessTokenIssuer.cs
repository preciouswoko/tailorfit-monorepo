using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure;

/// <summary>Short-lived access tokens; clients keep the session alive with refresh tokens.</summary>
internal sealed class JwtAccessTokenIssuer(JwtOptions options, TimeProvider clock) : IAccessTokenIssuer
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    public AccessToken Issue(User user)
    {
        var expires = clock.GetUtcNow().Add(Lifetime);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(options.Secret));
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new(JwtRegisteredClaimNames.Sub, user.Id)
        };

        if (user.Role == Roles.Admin)
        {
            foreach (var permission in AdminPermissions.ResolveEffective(user.AdminPermissions))
                claims.Add(new Claim(AdminPermissions.ClaimType, permission));
        }

        var jwt = new JwtSecurityToken(
            issuer: options.Issuer,
            audience: options.Audience,
            claims: claims,
            expires: expires.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        return new AccessToken(new JwtSecurityTokenHandler().WriteToken(jwt), expires);
    }
}
