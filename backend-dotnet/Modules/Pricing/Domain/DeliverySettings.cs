namespace TailorFit.Modules.Pricing.Domain;

/// <summary>
/// Platform-wide delivery switches an admin can flip without changing any tariff. One row. Placed orders keep what
/// they were charged; a switch only affects new checkouts.
/// </summary>
public sealed class DeliverySettings
{
    public const string SingletonId = "delivery";

    private DeliverySettings() { }

    public string Id { get; private set; } = SingletonId;

    /// <summary>When off, checkouts hold no extras buffer, whatever the tariff says.</summary>
    public bool ExtrasBufferEnabled { get; private set; } = true;

    public const int MaxFreeTripsPerMonth = 10;

    /// <summary>Free rider trips every customer gets each calendar month (0 = none). TailorFit pays the rider for them.</summary>
    public int FreeTripsPerMonth { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>The settings before any admin has changed them: the buffer is on.</summary>
    public static DeliverySettings Default() => new();

    /// <summary>Changes the given switches; a null leaves that switch as it is.</summary>
    public void Change(bool? extrasBufferEnabled, int? freeTripsPerMonth, string byUserId, string reason, DateTimeOffset now)
    {
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        if (freeTripsPerMonth is < 0 or > MaxFreeTripsPerMonth)
            throw new ArgumentOutOfRangeException(nameof(freeTripsPerMonth), $"Free trips per month must be 0 to {MaxFreeTripsPerMonth}.");

        if (extrasBufferEnabled is { } enabled) ExtrasBufferEnabled = enabled;
        if (freeTripsPerMonth is { } trips) FreeTripsPerMonth = trips;
        UpdatedAtUtc = now;
        UpdatedByUserId = byUserId;
        Reason = reason.Trim();
    }
}
