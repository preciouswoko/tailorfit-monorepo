namespace TailorFit.Modules.Identity.Domain;

/// <summary>
/// Append-only record of one field change on a user's profile (name, phone, gender, title, department, or profile photo).
/// Erased when the account is deleted (NDPA).
/// </summary>
public sealed class ProfileChangeLog
{
    public const int MaxFieldNameLength = 40;
    public const int MaxValueLength = 256;

    public static class FieldNames
    {
        public const string FullName = "FullName";
        public const string PhoneNumber = "PhoneNumber";
        public const string Gender = "Gender";
        public const string JobTitle = "JobTitle";
        public const string Department = "Department";
        public const string ProfilePhoto = "ProfilePhoto";
    }

    private ProfileChangeLog() { }

    public string Id { get; private set; } = $"PCH-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public string ChangedByUserId { get; private set; } = string.Empty;
    public string FieldName { get; private set; } = string.Empty;
    public string? OldValue { get; private set; }
    public string? NewValue { get; private set; }
    public DateTimeOffset ChangedAtUtc { get; private set; }

    public static ProfileChangeLog Record(
        string userId,
        string changedByUserId,
        string fieldName,
        string? oldValue,
        string? newValue,
        DateTimeOffset now) => new()
    {
        UserId = userId,
        ChangedByUserId = changedByUserId,
        FieldName = fieldName,
        OldValue = TrimOrNull(oldValue),
        NewValue = TrimOrNull(newValue),
        ChangedAtUtc = now
    };

    private static string? TrimOrNull(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= MaxValueLength ? trimmed : trimmed[..MaxValueLength];
    }
}
