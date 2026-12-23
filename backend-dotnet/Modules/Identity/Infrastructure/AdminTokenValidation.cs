using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure;

/// <summary>
/// Checks an admin's token against the account on every request, so suspending an admin or changing their permissions
/// takes effect at once instead of when the access token expires. Other roles are not looked up.
/// </summary>
internal static class AdminTokenValidation
{
    public static async Task RefreshAsync(TokenValidatedContext context)
    {
        if (context.Principal is not { } principal || !principal.IsInRole(Roles.Admin)) return;

        var users = context.HttpContext.RequestServices.GetRequiredService<IUserRepository>();
        var user = principal.UserId() is { } userId
            ? await users.FindByIdAsync(userId, context.HttpContext.RequestAborted)
            : null;
        if (user is null || user.IsDeleted || user.IsSuspended || user.Role != Roles.Admin)
        {
            context.Fail("The admin account is not active.");
            return;
        }

        var identity = (ClaimsIdentity)principal.Identity!;
        if (user.MustChangePassword)
        {
            // Live admin alerts wait too; TemporaryPasswordFilter answers for the API.
            if (context.HttpContext.Request.Path.StartsWithSegments(IdentityModule.HubPath))
            {
                context.Fail("The temporary password has not been changed.");
                return;
            }
            identity.AddClaim(new Claim(TemporaryPasswordFilter.ClaimType, "true"));
        }

        foreach (var claim in identity.FindAll(AdminPermissions.ClaimType).ToList())
            identity.RemoveClaim(claim);
        foreach (var permission in AdminPermissions.ResolveEffective(user.AdminPermissions))
            identity.AddClaim(new Claim(AdminPermissions.ClaimType, permission));
    }
}
