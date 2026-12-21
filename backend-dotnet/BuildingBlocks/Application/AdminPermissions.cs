namespace TailorFit.BuildingBlocks.Application;

/// <summary>Metadata describing one assignable admin permission for the staff RBAC UI.</summary>
public sealed record AdminPermissionDescriptor(string Key, string Label, string Description);

/// <summary>
/// Canonical admin RBAC permission keys shared across modules without cross-module coupling.
/// Legacy admin accounts whose stored permissions are null are treated as full <see cref="SuperAdmin"/>
/// so existing bootstrap admins are never locked out.
/// </summary>
public static class AdminPermissions
{
    public const string ClaimType = "tf_perm";

    public const string SuperAdmin = "super_admin";
    public const string UsersKyc = "users_kyc";
    public const string Orders = "orders";
    public const string Support = "support";
    public const string Finance = "finance";
    public const string Content = "content";
    public const string Compliance = "compliance";

    public static readonly IReadOnlyList<AdminPermissionDescriptor> Catalog =
    [
        new(SuperAdmin, "Super Admin", "Full access to every section plus creating and managing admin staff accounts."),
        new(UsersKyc, "Users & KYC", "View user directory, verify or reject Customer, Tailor, Rider and Guarantor KYC, and manage scan quotas."),
        new(Orders, "Orders & Logistics", "Inspect orders, override stages, and reassign delivery trips."),
        new(Support, "Support & Disputes", "Handle customer, tailor and rider tickets, disputes and measurement reminder settings."),
        new(Finance, "Finance & Payouts", "Manage payouts, refunds, fabric invoices, pricing rules, tailor debts, matching and Premium settings."),
        new(Content, "Content & Broadcasts", "Manage onboarding slides, popup campaigns, questionnaires and send broadcasts."),
        new(Compliance, "Compliance & Audit", "Manage blacklist, security alerts, legal documents and view the audit log."),
    ];

    public static readonly IReadOnlyList<string> AllKeys = Catalog.Select(c => c.Key).ToArray();

    private static readonly Dictionary<string, string> CanonicalByKey =
        AllKeys.ToDictionary(k => k, k => k, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves effective permission keys for an Admin account.
    /// Null (pre-RBAC legacy admins) or any set containing <see cref="SuperAdmin"/> grants every permission.
    /// </summary>
    public static IReadOnlyList<string> ResolveEffective(string? storedPermissions)
    {
        if (storedPermissions is null)
            return AllKeys;

        var parsed = storedPermissions
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(k => CanonicalByKey.TryGetValue(k, out var canonical) ? canonical : null)
            .Where(k => k is not null)
            .Select(k => k!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (parsed.Contains(SuperAdmin, StringComparer.Ordinal))
            return AllKeys;

        return parsed;
    }

    public static bool IsSuperAdmin(string? storedPermissions) =>
        storedPermissions is null || ResolveEffective(storedPermissions).Contains(SuperAdmin, StringComparer.Ordinal);

    /// <summary>
    /// Validates and canonicalizes a requested permission list. Returns null if empty or any key is unknown.
    /// If <see cref="SuperAdmin"/> is included, stores canonical <c>super_admin</c>.
    /// </summary>
    public static string? NormalizeForStorage(IEnumerable<string>? requested)
    {
        if (requested is null) return null;

        var normalized = new List<string>();
        foreach (var raw in requested)
        {
            if (string.IsNullOrWhiteSpace(raw) || !CanonicalByKey.TryGetValue(raw.Trim(), out var canonical))
                return null;
            if (!normalized.Contains(canonical, StringComparer.Ordinal))
                normalized.Add(canonical);
        }

        if (normalized.Count == 0) return null;
        if (normalized.Contains(SuperAdmin, StringComparer.Ordinal)) return SuperAdmin;

        return string.Join(',', AllKeys.Where(k => normalized.Contains(k, StringComparer.Ordinal)));
    }
}
