namespace TailorFit.Modules.Identity.Domain;

/// <summary>A single-use password reset link valid for 30 minutes. Only the token's SHA-256 hash is stored.</summary>
public sealed class PasswordResetToken
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(30);

    private PasswordResetToken() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string TokenHash { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? UsedAtUtc { get; private set; }

    public static PasswordResetToken Issue(string userId, string tokenHash, DateTimeOffset now) => new()
    {
        UserId = userId,
        TokenHash = tokenHash,
        CreatedAtUtc = now,
        ExpiresAtUtc = now.Add(Lifetime)
    };

    public bool CanBeUsed(DateTimeOffset now) => UsedAtUtc is null && now < ExpiresAtUtc;

    /// <summary>Marks the link used. Also used to cancel older links when a new one is requested.</summary>
    public void MarkUsed(DateTimeOffset now) => UsedAtUtc ??= now;
}
