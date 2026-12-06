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

    public DateTimeOffset? UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>The settings before any admin has changed them: the buffer is on.</summary>
    public static DeliverySettings Default() => new();

    public void SetExtrasBuffer(bool enabled, string byUserId, string reason, DateTimeOffset now)
    {
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        ExtrasBufferEnabled = enabled;
        UpdatedAtUtc = now;
        UpdatedByUserId = byUserId;
        Reason = reason.Trim();
    }
}
