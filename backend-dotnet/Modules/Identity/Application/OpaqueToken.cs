using System.Security.Cryptography;
using System.Text;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// Random bearer secrets (refresh tokens, reset links). The caller gets the token once; only its SHA-256 hash is
/// stored, so a database leak does not reveal usable tokens.
/// </summary>
public static class OpaqueToken
{
    public static (string Token, string Hash) Create()
    {
        var token = Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        return (token, Hash(token));
    }

    public static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
