using System.Security.Claims;

namespace TailorFit.BuildingBlocks.Api;

/// <summary>Reads the caller's identity strictly from validated JWT claims.</summary>
public static class ClaimsPrincipalExtensions
{
    public static string? UserId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier);

    public static string RoleOrDefault(this ClaimsPrincipal user, string fallback = "Customer") =>
        user.FindFirstValue(ClaimTypes.Role) ?? fallback;
}
