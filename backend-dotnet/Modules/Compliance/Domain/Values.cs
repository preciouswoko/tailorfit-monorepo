using System.Text.RegularExpressions;

namespace TailorFit.Modules.Compliance.Domain;

/// <summary>Normalizes and checks the values compliance records hold, so the same person always matches.</summary>
public static partial class ComplianceValues
{
    public const int MaxNameLength = 120;
    public const int MaxRelationshipLength = 60;
    public const int MaxAddressLength = 300;
    public const int MaxOccupationLength = 100;
    public const int MaxIdNumberLength = 40;

    public static string? Phone(string? value)
    {
        // Same rule as Identity's PhoneNumber: E.164 with spaces, dashes, dots or brackets as separators.
        var compact = Regex.Replace(value ?? string.Empty, @"[\s\-.()]", string.Empty);
        return E164().IsMatch(compact) ? compact : null;
    }

    public static string? Email(string? value)
    {
        var trimmed = value?.Trim().ToLowerInvariant();
        return trimmed is { Length: > 3 and <= 254 } && trimmed.Contains('@') && !trimmed.StartsWith('@') && !trimmed.EndsWith('@')
            ? trimmed
            : null;
    }

    public static string? IdNumber(string? value)
    {
        var compact = Regex.Replace(value ?? string.Empty, @"[\s\-/]", string.Empty).ToUpperInvariant();
        return compact.Length is >= 4 and <= MaxIdNumberLength && AlphaNumeric().IsMatch(compact) ? compact : null;
    }

    public static string? BankAccount(string? value)
    {
        var digits = Regex.Replace(value ?? string.Empty, @"[\s\-]", string.Empty).ToUpperInvariant();
        return digits.Length is >= 6 and <= 34 && AlphaNumeric().IsMatch(digits) ? digits : null;
    }

    public static string? Device(string? value)
    {
        var trimmed = value?.Trim();
        return trimmed is not null && DeviceId().IsMatch(trimmed) ? trimmed : null;
    }

    public static bool Text(string? value, int max) => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= max;

    /// <summary>Last 4 characters only, for showing an ID number back to its owner.</summary>
    public static string Mask(string value) => value.Length <= 4 ? new string('*', value.Length) : new string('*', value.Length - 4) + value[^4..];

    [GeneratedRegex(@"^\+[1-9][0-9]{7,14}$")]
    private static partial Regex E164();

    [GeneratedRegex("^[A-Z0-9]+$")]
    private static partial Regex AlphaNumeric();

    [GeneratedRegex("^[A-Za-z0-9_-]{8,64}$")]
    private static partial Regex DeviceId();
}
