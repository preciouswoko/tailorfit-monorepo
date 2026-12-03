using System.Security.Cryptography;
using System.Text;

namespace TailorFit.Api.Services;

public static class HmacVerifier
{
    public const int MaxReplaySkewSeconds = 300; // 5 minutes

    public static string ComputeSignature(string timestamp, string rawBody, string secret)
    {
        var canonical = $"{timestamp}.{rawBody}";
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static bool Verify(string? timestampHeader, string? signatureHeader, string rawBody, string secret, DateTimeOffset? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(secret) ||
            string.IsNullOrWhiteSpace(timestampHeader) ||
            string.IsNullOrWhiteSpace(signatureHeader))
        {
            return false;
        }

        if (!long.TryParse(timestampHeader, out var unixSeconds))
            return false;

        var now = nowUtc ?? DateTimeOffset.UtcNow;
        var skew = Math.Abs(now.ToUnixTimeSeconds() - unixSeconds);
        if (skew > MaxReplaySkewSeconds)
            return false;

        var expected = ComputeSignature(timestampHeader, rawBody, secret);
        var providedBytes = Encoding.UTF8.GetBytes(signatureHeader.Trim().ToLowerInvariant());
        var expectedBytes = Encoding.UTF8.GetBytes(expected);

        return providedBytes.Length == expectedBytes.Length &&
               CryptographicOperations.FixedTimeEquals(providedBytes, expectedBytes);
    }
}
