namespace TailorFit.Modules.Identity.Domain;

/// <summary>
/// One long-lived sign-in session token. Only its SHA-256 hash is stored. Every refresh rotates it: the old token is
/// revoked and a new one is issued in the same family. Presenting a revoked token again means it was stolen or
/// replayed, so the whole family is revoked and the user must sign in again.
/// </summary>
public sealed class RefreshToken
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromDays(30);

    private RefreshToken() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string FamilyId { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? ReplacedByTokenId { get; private set; }

    /// <summary>The device the session was started on (see <see cref="DeviceKeys"/>), so removing a device ends its sessions.</summary>
    public string? DeviceKey { get; private set; }

    public bool IsRevoked => RevokedAtUtc is not null;

    public static RefreshToken StartFamily(string userId, string tokenHash, DateTimeOffset now, string? deviceKey = null) =>
        Create(userId, Guid.NewGuid().ToString("N"), tokenHash, now, deviceKey);

    public bool IsExpired(DateTimeOffset now) => now >= ExpiresAtUtc;

    /// <summary>Revokes this token and returns its successor in the same family.</summary>
    public RefreshToken Rotate(string newTokenHash, DateTimeOffset now)
    {
        var next = Create(UserId, FamilyId, newTokenHash, now, DeviceKey);
        RevokedAtUtc = now;
        ReplacedByTokenId = next.Id;
        return next;
    }

    public void Revoke(DateTimeOffset now) => RevokedAtUtc ??= now;

    private static RefreshToken Create(string userId, string familyId, string tokenHash, DateTimeOffset now, string? deviceKey) => new()
    {
        DeviceKey = deviceKey,
        UserId = userId,
        FamilyId = familyId,
        TokenHash = tokenHash,
        CreatedAtUtc = now,
        ExpiresAtUtc = now.Add(Lifetime)
    };
}
