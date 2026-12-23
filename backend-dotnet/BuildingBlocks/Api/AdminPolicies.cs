using System.Security.Claims;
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

    /// <summary>For endpoints customers, tailors or riders share with admins: other roles pass, an admin needs Orders.</summary>
    public const string OrdersWhenAdmin = "Admin.OrdersWhenAdmin";

    /// <summary>Like <see cref="OrdersWhenAdmin"/>, for Support.</summary>
    public const string SupportWhenAdmin = "Admin.SupportWhenAdmin";

    /// <summary>Like <see cref="OrdersWhenAdmin"/>, for Finance.</summary>
    public const string FinanceWhenAdmin = "Admin.FinanceWhenAdmin";

    public static AuthorizationOptions AddTailorFitAdminPolicies(this AuthorizationOptions options)
    {
        AddPermissionPolicy(options, SuperAdmin, AdminPermissions.SuperAdmin);
        AddPermissionPolicy(options, UsersKyc, AdminPermissions.UsersKyc);
        AddPermissionPolicy(options, Orders, AdminPermissions.Orders);
        AddPermissionPolicy(options, Support, AdminPermissions.Support);
        AddPermissionPolicy(options, Finance, AdminPermissions.Finance);
        AddPermissionPolicy(options, Content, AdminPermissions.Content);
        AddPermissionPolicy(options, Compliance, AdminPermissions.Compliance);
        AddSharedEndpointPolicy(options, OrdersWhenAdmin, AdminPermissions.Orders);
        AddSharedEndpointPolicy(options, SupportWhenAdmin, AdminPermissions.Support);
        AddSharedEndpointPolicy(options, FinanceWhenAdmin, AdminPermissions.Finance);
        return options;
    }

    private static void AddPermissionPolicy(AuthorizationOptions options, string policyName, string requiredPermission)
    {
        options.AddPolicy(policyName, policy =>
        {
            policy.RequireRole("Admin");
            policy.RequireAssertion(ctx => HasPermission(ctx.User, requiredPermission));
        });
    }

    private static void AddSharedEndpointPolicy(AuthorizationOptions options, string policyName, string requiredPermission)
    {
        options.AddPolicy(policyName, policy =>
        {
            policy.RequireAuthenticatedUser();
            policy.RequireAssertion(ctx => !ctx.User.IsInRole("Admin") || HasPermission(ctx.User, requiredPermission));
        });
    }

    private static bool HasPermission(ClaimsPrincipal user, string requiredPermission) =>
        user.HasClaim(AdminPermissions.ClaimType, AdminPermissions.SuperAdmin)
        || user.HasClaim(AdminPermissions.ClaimType, requiredPermission);
}
