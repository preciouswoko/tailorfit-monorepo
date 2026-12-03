using System.Security.Cryptography;
using System.Text;

namespace TailorFit.Modules.Measurement.Infrastructure;

/// <summary>HMAC-SHA256 over "{timestamp}.{rawBody}" with a 5-minute replay window. Fails closed on any missing input.</summary>
public static class HmacVerifier
{
    public const int MaxReplaySkewSeconds = 300;

    public static string ComputeSignature(string timestamp, string rawBody, string secret)
    {
        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var hash = hmac.ComputeHash(Encoding.UTF8.GetBytes($"{timestamp}.{rawBody}"));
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
        if (Math.Abs(now.ToUnixTimeSeconds() - unixSeconds) > MaxReplaySkewSeconds)
            return false;

        var expected = Encoding.UTF8.GetBytes(ComputeSignature(timestampHeader, rawBody, secret));
        var provided = Encoding.UTF8.GetBytes(signatureHeader.Trim().ToLowerInvariant());
        return provided.Length == expected.Length && CryptographicOperations.FixedTimeEquals(provided, expected);
    }
}

internal sealed class HmacWebhookSignatureVerifier(IConfiguration config) : Application.IWebhookSignatureVerifier
{
    private readonly string? _secret = config["MODAL_WEBHOOK_HMAC_SECRET"];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_secret);

    public bool Verify(string? timestamp, string? signature, string rawBody) =>
        IsConfigured && HmacVerifier.Verify(timestamp, signature, rawBody, _secret!);
}
