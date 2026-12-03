namespace TailorFit.Modules.Identity.Domain;

/// <summary>
/// International phone numbers in E.164 form: "+", a country code, then the number, 8 to 15 digits in total.
/// TailorFit launches worldwide, so numbers must always carry their country code.
/// </summary>
public static class PhoneNumber
{
    private const int MinDigits = 8;
    private const int MaxDigits = 15;

    /// <summary>Accepts spaces, dashes, dots and brackets as separators; returns null if the number is not valid E.164.</summary>
    public static string? Normalize(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;

        var trimmed = input.Trim();
        if (!trimmed.StartsWith('+')) return null;

        var digits = new string(trimmed[1..].Where(c => !IsSeparator(c)).ToArray());
        if (digits.Length is < MinDigits or > MaxDigits || !digits.All(char.IsAsciiDigit) || digits[0] == '0')
            return null;

        return "+" + digits;
    }

    private static bool IsSeparator(char c) => c is ' ' or '-' or '.' or '(' or ')';
}
