using Microsoft.AspNetCore.Authorization;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.BuildingBlocks.Api;

/// <summary>ASP.NET Core authorization policies for scoped Admin RBAC permissions.</summary>
public static class AdminPolicies
{
    public const string SuperAdmin = "Admin.SuperAdmin";
    public const string UsersKyc = "Admin.UsersKyc";
    public const string Orders = "Admin.Orders";
    public const string Support = "Admin.Support";
    public const string Finance = "Admin.Finance";
    public const string Content = "Admin.Content";
    public const string Compliance = "Admin.Compliance";

    public static AuthorizationOptions AddTailorFitAdminPolicies(this AuthorizationOptions options)
    {
        AddPermissionPolicy(options, SuperAdmin, AdminPermissions.SuperAdmin);
        AddPermissionPolicy(options, UsersKyc, AdminPermissions.UsersKyc);
        AddPermissionPolicy(options, Orders, AdminPermissions.Orders);
        AddPermissionPolicy(options, Support, AdminPermissions.Support);
        AddPermissionPolicy(options, Finance, AdminPermissions.Finance);
        AddPermissionPolicy(options, Content, AdminPermissions.Content);
        AddPermissionPolicy(options, Compliance, AdminPermissions.Compliance);
        return options;
    }

    private static void AddPermissionPolicy(AuthorizationOptions options, string policyName, string requiredPermission)
    {
        options.AddPolicy(policyName, policy =>
        {
            policy.RequireRole("Admin");
            policy.RequireAssertion(ctx =>
                ctx.User.HasClaim(AdminPermissions.ClaimType, AdminPermissions.SuperAdmin)
                || ctx.User.HasClaim(AdminPermissions.ClaimType, requiredPermission));
        });
    }
}
