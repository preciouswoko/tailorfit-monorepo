namespace TailorFit.Modules.Pricing.Domain;

/// <summary>
/// Free rider trips an admin gives one customer (a welcome or goodwill gesture). The customer pays nothing for the trip;
/// TailorFit still pays the rider their usual share of the trip's tariff fee.
/// </summary>
public sealed class FreeTripGrant
{
    public const int MaxTrips = 20;

    private FreeTripGrant() { }

    public string Id { get; private set; } = $"FTG-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomerUserId { get; private set; } = string.Empty;
    public int Trips { get; private set; }
    public int Remaining { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string GrantedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset GrantedAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RevokedAtUtc { get; private set; }
    public string? RevokedByUserId { get; private set; }
    public string? RevokeReason { get; private set; }

    public static FreeTripGrant Create(
        string customerUserId, int trips, string reason, string grantedByUserId, DateTimeOffset? expiresAtUtc, DateTimeOffset now)
    {
        if (trips is < 1 or > MaxTrips) throw new ArgumentOutOfRangeException(nameof(trips), $"Grant 1 to {MaxTrips} trips.");
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        if (expiresAtUtc is { } expires && expires <= now) throw new ArgumentException("The expiry must be in the future.", nameof(expiresAtUtc));

        return new FreeTripGrant
        {
            CustomerUserId = customerUserId,
            Trips = trips,
            Remaining = trips,
            Reason = reason.Trim(),
            GrantedByUserId = grantedByUserId,
            GrantedAtUtc = now,
            ExpiresAtUtc = expiresAtUtc
        };
    }

    public bool IsUsable(DateTimeOffset now) => RevokedAtUtc is null && Remaining > 0 && (ExpiresAtUtc is null || ExpiresAtUtc > now);

    public void Take(DateTimeOffset now)
    {
        if (!IsUsable(now)) throw new InvalidOperationException("This grant has no free trips left.");
        Remaining--;
    }

    /// <summary>A trip from a cancelled order comes back, unless the grant was revoked.</summary>
    public void GiveBack()
    {
        if (RevokedAtUtc is null && Remaining < Trips) Remaining++;
    }

    public void Revoke(string byUserId, string reason, DateTimeOffset now)
    {
        if (RevokedAtUtc is not null) throw new InvalidOperationException("This grant is already revoked.");
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        RevokedAtUtc = now;
        RevokedByUserId = byUserId;
        RevokeReason = reason.Trim();
        Remaining = 0;
    }
}

/// <summary>Where a free trip came from.</summary>
public enum FreeTripSource
{
    /// <summary>The customer's free trips for the calendar month (a platform setting).</summary>
    Monthly,

    /// <summary>Trips an admin gave this customer.</summary>
    Grant
}

/// <summary>
/// One free trip used on an order. Monthly uses take a numbered slot (1, 2, ...) for the month, and a unique index on
/// the slot stops two checkouts at the same moment from both using the last free trip. Released when the order is
/// cancelled.
/// </summary>
public sealed class FreeTripUse
{
    private FreeTripUse() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string OrderId { get; private set; } = string.Empty;
    public string CustomerUserId { get; private set; } = string.Empty;
    public string TripKind { get; private set; } = string.Empty;
    public FreeTripSource Source { get; private set; }
    public string? GrantId { get; private set; }
    public string MonthKey { get; private set; } = string.Empty;
    public int? MonthlySlot { get; private set; }
    public DateTimeOffset UsedAtUtc { get; private set; }
    public DateTimeOffset? ReleasedAtUtc { get; private set; }

    public static FreeTripUse Monthly(string orderId, string customerUserId, string tripKind, int slot, DateTimeOffset now) => new()
    {
        OrderId = orderId,
        CustomerUserId = customerUserId,
        TripKind = tripKind,
        Source = FreeTripSource.Monthly,
        MonthKey = FreeTripMonth.Key(now),
        MonthlySlot = slot,
        UsedAtUtc = now
    };

    public static FreeTripUse FromGrant(string orderId, string customerUserId, string tripKind, string grantId, DateTimeOffset now) => new()
    {
        OrderId = orderId,
        CustomerUserId = customerUserId,
        TripKind = tripKind,
        Source = FreeTripSource.Grant,
        GrantId = grantId,
        MonthKey = FreeTripMonth.Key(now),
        UsedAtUtc = now
    };

    public void Release(DateTimeOffset now) => ReleasedAtUtc ??= now;
}

/// <summary>Monthly free trips reset on the 1st of each month, UTC.</summary>
public static class FreeTripMonth
{
    public static string Key(DateTimeOffset at) => at.UtcDateTime.ToString("yyyy-MM");
}
