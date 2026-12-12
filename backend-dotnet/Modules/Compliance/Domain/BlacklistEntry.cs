namespace TailorFit.Modules.Compliance.Domain;

public enum BlacklistKind
{
    Email,
    Phone,
    IdNumber,
    Device,
    BankAccount
}

/// <summary>
/// A value that may not be used on TailorFit: matching accounts can't sign up, sign in or renew sessions, and matching
/// people can't be guarantors. Lifting an entry keeps it, with who lifted it and why. At most one active entry per value.
/// </summary>
public sealed class BlacklistEntry
{
    public const int MaxValueLength = 254;
    public const int MaxReasonLength = 500;
    public const int MaxEvidenceLength = 2000;

    private BlacklistEntry() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public BlacklistKind Kind { get; private set; }
    public string Value { get; private set; } = string.Empty;
    public string Reason { get; private set; } = string.Empty;
    public string? Evidence { get; private set; }
    public string CreatedBy { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public string? RemovedBy { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }
    public string? RemovalReason { get; private set; }

    public bool IsActive => RemovedAtUtc is null;

    /// <summary>The value as stored and matched, or null when it isn't valid for the kind.</summary>
    public static string? Normalize(BlacklistKind kind, string? value) => kind switch
    {
        BlacklistKind.Email => ComplianceValues.Email(value),
        BlacklistKind.Phone => ComplianceValues.Phone(value),
        BlacklistKind.IdNumber => ComplianceValues.IdNumber(value),
        BlacklistKind.Device => ComplianceValues.Device(value),
        BlacklistKind.BankAccount => ComplianceValues.BankAccount(value),
        _ => null
    };

    public static (BlacklistEntry? Entry, string? Error) Create(
        BlacklistKind kind, string? value, string? reason, string? evidence, string adminUserId, DateTimeOffset now)
    {
        var normalized = Normalize(kind, value);
        if (normalized is null || normalized.Length > MaxValueLength)
            return (null, $"value is not a valid {kind}.");
        if (!IsValidReason(reason))
            return (null, $"reason is required (max {MaxReasonLength} characters).");
        if (evidence?.Length > MaxEvidenceLength)
            return (null, $"evidence is too long (max {MaxEvidenceLength} characters).");

        return (new BlacklistEntry
        {
            Kind = kind,
            Value = normalized,
            Reason = reason!.Trim(),
            Evidence = string.IsNullOrWhiteSpace(evidence) ? null : evidence.Trim(),
            CreatedBy = adminUserId,
            CreatedAtUtc = now
        }, null);
    }

    public static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= MaxReasonLength;

    /// <summary>Only while active.</summary>
    public void Lift(string adminUserId, string reason, DateTimeOffset now)
    {
        RemovedBy = adminUserId;
        RemovedAtUtc = now;
        RemovalReason = reason.Trim();
    }
}
