using System.Security.Cryptography;
using System.Text;

namespace TailorFit.BuildingBlocks.Domain;

/// <summary>Four-digit handover codes, drawn from a cryptographic random source and compared in constant time.</summary>
public static class HandoverCode
{
    public const int Length = 4;

    public static string New() => RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4");

    /// <summary>A new code that differs from <paramref name="other"/>, so the two codes of a trip are never the same.</summary>
    public static string NewUnlike(string? other)
    {
        string code;
        do code = New(); while (code == other);
        return code;
    }

    public static bool Matches(string expected, string? given)
    {
        var typed = (given ?? string.Empty).Trim();
        return typed.Length == Length
            && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(expected), Encoding.ASCII.GetBytes(typed));
    }
}
