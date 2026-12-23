using System.Security.Cryptography;
using System.Text;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

public interface IPasswordThrottleRepository
{
    /// <summary>Counts one try under <paramref name="key"/>, one at a time per key. Returns the wait when it is refused.</summary>
    Task<TimeSpan?> TryCountAsync(string key, string? userId, DateTimeOffset now, CancellationToken ct = default);

    Task DeleteAsync(string key, CancellationToken ct = default);
    Task DeleteForUserAsync(string userId, CancellationToken ct = default);
    Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken ct = default);
}

/// <summary>A counted password try. <see cref="Refusal"/> is set when the password must not be checked at all.</summary>
public sealed record PasswordAttempt(string Key, Error? Refusal);

/// <summary>
/// Slows down password guessing per account, wherever the tries come from (T41c). Call <see cref="BeginAsync"/> before
/// checking a password and <see cref="SucceededAsync"/> when it was right. An app install the owner already uses is
/// counted on its own, so a stranger's guesses never lock the owner out of their phone. An email or phone without an
/// account is slowed the same way, so the 429 doesn't reveal which accounts exist.
/// </summary>
public sealed class PasswordAttempts(IPasswordThrottleRepository throttles, IKnownDeviceRepository devices, TimeProvider clock)
{
    public async Task<PasswordAttempt> BeginAsync(User user, ClientOrigin origin, CancellationToken ct = default) =>
        await BeginAsync(await KeyForAsync(user, origin, ct), user.Id, ct);

    /// <param name="identifier">The normalized email or phone number that has no account.</param>
    /// <param name="ct">Cancels the call.</param>
    public Task<PasswordAttempt> BeginUnknownAsync(string identifier, CancellationToken ct = default) =>
        BeginAsync("none:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(identifier))), null, ct);

    public Task SucceededAsync(PasswordAttempt attempt, CancellationToken ct = default) => throttles.DeleteAsync(attempt.Key, ct);

    /// <summary>After a password reset: the owner can sign in straight away, on any device.</summary>
    public Task ClearAsync(string userId, CancellationToken ct = default) => throttles.DeleteForUserAsync(userId, ct);

    private async Task<PasswordAttempt> BeginAsync(string key, string? userId, CancellationToken ct)
    {
        var wait = await throttles.TryCountAsync(key, userId, clock.GetUtcNow(), ct);
        return new PasswordAttempt(key, wait is { } delay ? Error.TooManyRequests(Messages.TooManyWrongPasswords(delay), delay) : null);
    }

    private async Task<string> KeyForAsync(User user, ClientOrigin origin, CancellationToken ct)
    {
        // Only the random install id proves a device: anyone can send the owner's User-Agent.
        if (string.IsNullOrEmpty(origin.DeviceId)) return $"user:{user.Id}";

        var deviceKey = DeviceKeys.For(origin);
        var known = (await devices.ListForUserAsync(user.Id, ct)).Any(d => d.IsActive && d.DeviceKey == deviceKey);
        return known ? $"user:{user.Id}:{deviceKey}" : $"user:{user.Id}";
    }
}
