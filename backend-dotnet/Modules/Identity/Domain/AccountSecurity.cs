using System.Security.Cryptography;
using System.Text;
using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Identity.Domain;

/// <summary>Kinds of <see cref="SecurityEvent"/>.</summary>
public static class SecurityEventTypes
{
    public const string SignUp = "SignUp";
    public const string SignIn = "SignIn";
    public const string SignInFailed = "SignInFailed";
    public const string SignInChallenged = "SignInChallenged";
    public const string NewDevice = "NewDevice";
    public const string NewCountry = "NewCountry";
    public const string RepeatedFailedSignIns = "RepeatedFailedSignIns";
    public const string DeviceRemoved = "DeviceRemoved";
    public const string SignedOutEverywhere = "SignedOutEverywhere";
    public const string DormantAlert = "DormantAlert";
    public const string KycSubmitted = "KycSubmitted";
    public const string PayoutAccountChanged = "PayoutAccountChanged";
    public const string DeletionRequested = "DeletionRequested";
    public const string DeletionCancelled = "DeletionCancelled";

    public static readonly IReadOnlyList<string> All =
    [
        SignUp,
        SignIn,
        SignInFailed,
        SignInChallenged,
        NewDevice,
        NewCountry,
        RepeatedFailedSignIns,
        DeviceRemoved,
        SignedOutEverywhere,
        DormantAlert,
        KycSubmitted,
        PayoutAccountChanged,
        DeletionRequested,
        DeletionCancelled
    ];

    public static string? Match(string? type) =>
        All.FirstOrDefault(t => string.Equals(t, type, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Identifies a device: the app's install id when sent, otherwise a hash of the User-Agent.</summary>
public static class DeviceKeys
{
    public static string For(ClientOrigin origin) =>
        origin.DeviceId is { Length: > 0 } id
            ? $"id-{id}"
            : "ua-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(origin.UserAgent ?? "unknown")))[..16].ToLowerInvariant();

    /// <summary>A readable name for the device list, from the User-Agent.</summary>
    public static string LabelFor(string? userAgent)
    {
        var ua = userAgent ?? string.Empty;
        var platform =
            ua.Contains("Android", StringComparison.OrdinalIgnoreCase) ? "Android" :
            ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) || ua.Contains("iOS", StringComparison.OrdinalIgnoreCase) ? "iPhone" :
            ua.Contains("iPad", StringComparison.OrdinalIgnoreCase) ? "iPad" :
            ua.Contains("Windows", StringComparison.OrdinalIgnoreCase) ? "Windows" :
            ua.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) ? "Mac" :
            ua.Contains("Linux", StringComparison.OrdinalIgnoreCase) ? "Linux" : "Unknown device";
        var app =
            ua.Contains("TailorFit", StringComparison.OrdinalIgnoreCase) || ua.Contains("Dart", StringComparison.OrdinalIgnoreCase) ? "app" :
            ua.Contains("Mozilla", StringComparison.OrdinalIgnoreCase) ? "browser" : null;
        return app is null ? platform : $"{platform} {app}";
    }
}

/// <summary>A device that has signed in to an account. Removing it ends its sessions; its next sign-in needs a code.</summary>
public sealed class KnownDevice
{
    private KnownDevice() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string DeviceKey { get; private set; } = string.Empty;
    public string Label { get; private set; } = string.Empty;
    public DateTimeOffset FirstSeenAtUtc { get; private set; }
    public DateTimeOffset LastSeenAtUtc { get; private set; }
    public string? LastIpAddress { get; private set; }
    public string? LastCountry { get; private set; }
    public DateTimeOffset? RemovedAtUtc { get; private set; }

    public bool IsActive => RemovedAtUtc is null;

    public static KnownDevice Register(string userId, string deviceKey, ClientOrigin origin, string? country, DateTimeOffset now) => new()
    {
        UserId = userId,
        DeviceKey = deviceKey,
        Label = DeviceKeys.LabelFor(origin.UserAgent),
        FirstSeenAtUtc = now,
        LastSeenAtUtc = now,
        LastIpAddress = origin.IpAddress,
        LastCountry = country
    };

    public void Seen(ClientOrigin origin, string? country, DateTimeOffset now)
    {
        LastSeenAtUtc = now;
        LastIpAddress = origin.IpAddress;
        LastCountry = country ?? LastCountry;
        Label = DeviceKeys.LabelFor(origin.UserAgent);
        RemovedAtUtc = null;
    }

    public void Remove(DateTimeOffset now) => RemovedAtUtc ??= now;
}

/// <summary>
/// One geo-tagged account event: IP, country from IP geolocation, device-reported location and device. Append-only,
/// kept for <see cref="Retention"/> (docs/NDPA_DATA_POLICY.md).
/// </summary>
public sealed class SecurityEvent
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(365);
    public const int MaxDetailLength = 500;

    private SecurityEvent() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string Type { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public string? IpAddress { get; private set; }
    public string? Country { get; private set; }
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }
    public string? DeviceKey { get; private set; }
    public string? DeviceLabel { get; private set; }
    public string? Detail { get; private set; }

    public static SecurityEvent Record(
        string userId, string type, ClientOrigin origin, string? country, DateTimeOffset now, string? detail = null) => new()
        {
            UserId = userId,
            Type = type,
            CreatedAtUtc = now,
            IpAddress = origin.IpAddress,
            Country = country,
            Latitude = origin.Latitude,
            Longitude = origin.Longitude,
            DeviceKey = origin == ClientOrigin.Unknown ? null : DeviceKeys.For(origin),
            DeviceLabel = origin == ClientOrigin.Unknown ? null : DeviceKeys.LabelFor(origin.UserAgent),
            Detail = detail is { Length: > MaxDetailLength } ? detail[..MaxDetailLength] : detail
        };
}

/// <summary>
/// A sign-in waiting for the 6-digit code emailed to the account owner. Only a hash of the code is stored.
/// Valid for <see cref="Lifetime"/>, single use, and ends after <see cref="MaxAttempts"/> wrong codes.
/// </summary>
public sealed class LoginChallenge
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public const int MaxAttempts = 5;

    private LoginChallenge() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string CodeHash { get; private set; } = string.Empty;
    public string DeviceKey { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public int FailedAttempts { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }

    public static (LoginChallenge Challenge, string Code) Issue(string userId, string deviceKey, DateTimeOffset now)
    {
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var challenge = new LoginChallenge
        {
            UserId = userId,
            DeviceKey = deviceKey,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(Lifetime)
        };
        challenge.CodeHash = HashCode(challenge.Id, code);
        return (challenge, code);
    }

    public bool IsOpen(DateTimeOffset now) => CompletedAtUtc is null && now < ExpiresAtUtc && FailedAttempts < MaxAttempts;

    /// <summary>True and completes the challenge when the code matches; otherwise counts a failed attempt.</summary>
    public bool TryComplete(string? code, DateTimeOffset now)
    {
        if (!IsOpen(now)) return false;

        var expected = Encoding.ASCII.GetBytes(CodeHash);
        var actual = Encoding.ASCII.GetBytes(HashCode(Id, code ?? string.Empty));
        if (CryptographicOperations.FixedTimeEquals(expected, actual))
        {
            CompletedAtUtc = now;
            return true;
        }

        FailedAttempts++;
        return false;
    }

    private static string HashCode(string challengeId, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{challengeId}:{code}"))).ToLowerInvariant();
}
