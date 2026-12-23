namespace TailorFit.Modules.Identity.Domain;

/// <summary>
/// Wrong passwords in a row for one account, or for an email or phone that has no account (T41c). From
/// <see cref="FreeAttempts"/> on, each one makes the next try wait longer, up to <see cref="MaxDelay"/>, so guessing
/// from many addresses is slow while the owner is never locked out for long.
/// </summary>
public sealed class PasswordThrottle
{
    public const int FreeAttempts = 5;
    public static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxDelay = TimeSpan.FromMinutes(15);

    /// <summary>The count starts again after this long without a try.</summary>
    public static readonly TimeSpan ForgetAfter = TimeSpan.FromHours(24);

    private PasswordThrottle() { }

    public string Key { get; private set; } = string.Empty;

    /// <summary>Null when the email or phone typed in has no account.</summary>
    public string? UserId { get; private set; }

    public int Attempts { get; private set; }
    public DateTimeOffset LastAttemptAtUtc { get; private set; }
    public DateTimeOffset? BlockedUntilUtc { get; private set; }

    public static PasswordThrottle Start(string key, string? userId) => new() { Key = key, UserId = userId };

    /// <summary>
    /// Counts a try before its password is checked, so tries sent at the same time can't share one count. Returns how
    /// long to wait when the try is refused; a refused try isn't counted. A correct password removes the throttle.
    /// </summary>
    public TimeSpan? TryCount(DateTimeOffset now)
    {
        if (BlockedUntilUtc is { } until && until > now) return until - now;
        if (now - LastAttemptAtUtc >= ForgetAfter) Attempts = 0;

        Attempts++;
        LastAttemptAtUtc = now;
        BlockedUntilUtc = Attempts < FreeAttempts ? null : now + DelayAfter(Attempts);
        return null;
    }

    private static TimeSpan DelayAfter(int attempts)
    {
        var doublings = Math.Min(attempts - FreeAttempts, 10);
        var delay = FirstDelay * Math.Pow(2, doublings);
        return delay < MaxDelay ? delay : MaxDelay;
    }
}
