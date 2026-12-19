using System.Security.Cryptography;
using System.Text;

namespace TailorFit.Modules.Dispatch.Domain;

/// <summary>The two handovers of every trip: the rider collecting the goods, and the rider handing them over.</summary>
public enum HandoverStage
{
    Pickup,
    Dropoff
}

/// <summary>Who holds a handover code and reads it out to the rider: the person handing over or receiving the goods.</summary>
public enum HandoverParty
{
    Customer,
    Tailor
}

/// <summary>
/// Proof that one handover happened (T21): the rider typed the code the other person read out to them (unless the
/// customer turned their PIN off for their own handovers), optionally with a photo of the goods. Append-only; one per
/// stage per trip.
/// </summary>
public sealed class LegHandover
{
    private LegHandover() { }

    public string Id { get; private set; } = $"HND-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string LegId { get; private set; } = string.Empty;
    public HandoverStage Stage { get; private set; }
    public string RiderUserId { get; private set; } = string.Empty;

    /// <summary>An optional photo of the goods in private object storage, shown through short-lived links only.</summary>
    public string? PhotoObjectKey { get; private set; }

    /// <summary>Where the rider's phone said they were, when it shared that.</summary>
    public double? Latitude { get; private set; }
    public double? Longitude { get; private set; }

    public DateTimeOffset RecordedAtUtc { get; private set; }

    /// <summary>When the photo was deleted under the retention schedule (T41); <see cref="PhotoObjectKey"/> is then null.</summary>
    public DateTimeOffset? PhotoDeletedAtUtc { get; private set; }

    internal void ClearLocation()
    {
        Latitude = null;
        Longitude = null;
    }

    internal static LegHandover Record(
        string legId, HandoverStage stage, string riderUserId, string? photoObjectKey, double? latitude, double? longitude, DateTimeOffset now) =>
        new()
        {
            LegId = legId,
            Stage = stage,
            RiderUserId = riderUserId,
            PhotoObjectKey = photoObjectKey,
            Latitude = latitude,
            Longitude = longitude,
            RecordedAtUtc = now
        };
}

/// <summary>What happened when a rider tried to record a handover.</summary>
public enum HandoverResult
{
    Verified,

    /// <summary>The trip isn't this rider's.</summary>
    NotYourTrip,

    /// <summary>The trip has no rider yet, or is finished or cancelled.</summary>
    NotActive,

    /// <summary>This stage isn't next: the goods must be collected first, or this handover is already recorded.</summary>
    OutOfOrder,

    /// <summary>The code didn't match; <see cref="HandoverOutcome.AttemptsLeft"/> says how many tries remain.</summary>
    WrongCode,

    /// <summary>Too many wrong codes: the code was replaced and handovers on this trip pause until the lock ends.</summary>
    Locked
}

public sealed record HandoverOutcome(HandoverResult Result, int AttemptsLeft = 0, DateTimeOffset? LockedUntilUtc = null)
{
    /// <summary>True when this attempt used up the last try and a new code was issued.</summary>
    public bool CodeReplaced { get; init; }
}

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

/// <summary>
/// A customer's choice about the PIN for their own handovers (the fabric pickup and the garment drop-off). On by
/// default. Turned off, the rider records those handovers with nothing to enter. The tailor's handovers always need their
/// PIN, because the fabric reaching the tailor releases money.
/// </summary>
public sealed class CustomerHandoverSettings
{
    private CustomerHandoverSettings() { }

    public string CustomerUserId { get; private set; } = string.Empty;
    public bool RequirePin { get; private set; } = true;
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static CustomerHandoverSettings Create(string customerUserId, DateTimeOffset now) =>
        new() { CustomerUserId = customerUserId, RequirePin = true, UpdatedAtUtc = now };

    /// <summary>True when this changed the setting.</summary>
    public bool Set(bool requirePin, DateTimeOffset now)
    {
        if (RequirePin == requirePin) return false;
        RequirePin = requirePin;
        UpdatedAtUtc = now;
        return true;
    }
}
