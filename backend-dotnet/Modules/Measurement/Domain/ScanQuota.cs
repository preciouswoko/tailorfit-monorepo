namespace TailorFit.Modules.Measurement.Domain;

/// <summary>
/// One scan counted against a user's monthly allowance (T25). Free users take a numbered slot (1, 2, ...) for the month,
/// and a unique index on the slot stops two scans started at the same moment from both taking the last one. Premium
/// scans are recorded without a slot. A failed scan gives its slot back. Holds no body data, so deleting scan data
/// (NDPA) leaves it: otherwise deleting scans would reset the allowance.
/// </summary>
public sealed class ScanQuotaUse
{
    private ScanQuotaUse() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string ScanId { get; private set; } = string.Empty;
    public string MonthKey { get; private set; } = string.Empty;
    public int? Slot { get; private set; }
    public DateTimeOffset UsedAtUtc { get; private set; }
    public DateTimeOffset? ReleasedAtUtc { get; private set; }

    public static ScanQuotaUse Take(string userId, string scanId, int? slot, DateTimeOffset now) => new()
    {
        UserId = userId,
        ScanId = scanId,
        MonthKey = ScanMonth.Key(now),
        Slot = slot,
        UsedAtUtc = now
    };

    public void Release(DateTimeOffset now) => ReleasedAtUtc ??= now;
}

/// <summary>Extra scans support gives one user for one calendar month, for example after a failed Premium payment.</summary>
public sealed class ScanQuotaGrant
{
    public const int MaxExtraScans = 500;
    public const int MaxReasonLength = 300;

    private ScanQuotaGrant() { }

    public string Id { get; private set; } = $"SQG-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public string MonthKey { get; private set; } = string.Empty;
    public int ExtraScans { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string GrantedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static bool IsValidReason(string? reason) => !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength;

    public static ScanQuotaGrant Create(string userId, int extraScans, string reason, string grantedByUserId, DateTimeOffset now)
    {
        if (extraScans is < 1 or > MaxExtraScans) throw new ArgumentOutOfRangeException(nameof(extraScans), $"Grant 1 to {MaxExtraScans} scans.");
        if (!IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        return new ScanQuotaGrant
        {
            UserId = userId,
            MonthKey = ScanMonth.Key(now),
            ExtraScans = extraScans,
            Reason = reason.Trim(),
            GrantedByUserId = grantedByUserId,
            CreatedAtUtc = now
        };
    }
}

/// <summary>Recurring monthly scan allowance override for a specific user (replaces the default FreeScansPerMonth).</summary>
public sealed class ScanQuotaOverride
{
    public const int MaxMonthlyScans = 1000;
    public const int MaxReasonLength = 300;

    private ScanQuotaOverride() { }

    public string UserId { get; private set; } = string.Empty;
    public int MonthlyScans { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string UpdatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength;

    public static ScanQuotaOverride Create(string userId, int monthlyScans, string reason, string adminUserId, DateTimeOffset now)
    {
        if (monthlyScans is < 0 or > MaxMonthlyScans)
            throw new ArgumentOutOfRangeException(nameof(monthlyScans), $"Monthly scans must be 0 to {MaxMonthlyScans}.");
        if (!IsValidReason(reason))
            throw new ArgumentException("A reason is required.", nameof(reason));
        return new ScanQuotaOverride
        {
            UserId = userId,
            MonthlyScans = monthlyScans,
            Reason = reason.Trim(),
            UpdatedByUserId = adminUserId,
            UpdatedAtUtc = now
        };
    }

    public void Update(int monthlyScans, string reason, string adminUserId, DateTimeOffset now)
    {
        if (monthlyScans is < 0 or > MaxMonthlyScans)
            throw new ArgumentOutOfRangeException(nameof(monthlyScans), $"Monthly scans must be 0 to {MaxMonthlyScans}.");
        if (!IsValidReason(reason))
            throw new ArgumentException("A reason is required.", nameof(reason));
        MonthlyScans = monthlyScans;
        Reason = reason.Trim();
        UpdatedByUserId = adminUserId;
        UpdatedAtUtc = now;
    }
}

/// <summary>Scan allowances reset on the 1st of each month, UTC.</summary>
public static class ScanMonth
{
    public static string Key(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM");

    public static DateTimeOffset NextReset(DateTimeOffset at)
    {
        var utc = at.UtcDateTime;
        return new DateTimeOffset(utc.Year, utc.Month, 1, 0, 0, 0, TimeSpan.Zero).AddMonths(1);
    }
}
