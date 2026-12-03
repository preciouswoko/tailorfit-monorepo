namespace TailorFit.Modules.Identity.Domain;

/// <summary>
/// A user's consent to one processing purpose under one version of the policy (NDPA). Records are never edited:
/// withdrawing stamps <see cref="WithdrawnAtUtc"/>, and consenting again creates a new record, so the history stays.
/// </summary>
public sealed class ConsentRecord
{
    private ConsentRecord() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string Purpose { get; private set; } = string.Empty;
    public string PolicyVersion { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public DateTimeOffset? WithdrawnAtUtc { get; private set; }

    public bool IsActive => WithdrawnAtUtc is null;

    public static ConsentRecord Grant(string userId, string purpose, string policyVersion, DateTimeOffset now) => new()
    {
        UserId = userId,
        Purpose = purpose,
        PolicyVersion = policyVersion,
        GrantedAtUtc = now
    };

    public void Withdraw(DateTimeOffset now) => WithdrawnAtUtc ??= now;
}

/// <summary>The purposes users can consent to, and the policy version each currently requires.</summary>
public static class ConsentPolicies
{
    public const string BodyScanProcessing = "BodyScanProcessing";

    /// <summary>Bump when docs/NDPA_DATA_POLICY.md changes in a way users must agree to again.</summary>
    public const string BodyScanPolicyVersion = "2026-12-03";

    private static readonly Dictionary<string, string> Current = new(StringComparer.Ordinal)
    {
        [BodyScanProcessing] = BodyScanPolicyVersion
    };

    public static string? CurrentVersionOf(string purpose) => Current.GetValueOrDefault(purpose);
}
