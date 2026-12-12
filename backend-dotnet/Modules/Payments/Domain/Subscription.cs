namespace TailorFit.Modules.Payments.Domain;

/// <summary>
/// What an admin sets for TailorFit Premium (T25): whether it is on sale, its monthly price, and how many scans a free
/// user gets each month. One row. A price change makes a new provider plan for new subscribers; existing subscribers
/// keep the plan they joined, as Paystack plans can't change price for people already on them.
/// </summary>
public sealed class PremiumSettings
{
    public const string SingletonId = "default";
    public const long MinPriceMinor = 10_000;
    public const long MaxPriceMinor = 100_000_000;
    public const int MaxFreeScansPerMonth = 100;
    public static readonly string[] Currencies = ["NGN"];

    private PremiumSettings() { }

    public string Id { get; private set; } = SingletonId;

    /// <summary>Off until an admin confirms the price and switches it on.</summary>
    public bool Enabled { get; private set; }

    public long PriceMinor { get; private set; } = 250_000;
    public string Currency { get; private set; } = "NGN";
    public int FreeScansPerMonth { get; private set; } = 3;

    /// <summary>The provider plan new subscribers join, or null until the first checkout at the current price.</summary>
    public string? ProviderPlanCode { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }

    public static PremiumSettings Default(DateTimeOffset now) => new() { UpdatedAtUtc = now };

    public static string? Validate(long priceMinor, string? currency, int freeScansPerMonth)
    {
        if (priceMinor is < MinPriceMinor or > MaxPriceMinor)
            return $"priceMinor must be between {MinPriceMinor} and {MaxPriceMinor}.";
        if (currency is null || !Currencies.Contains(currency)) return "currency must be NGN.";
        if (freeScansPerMonth is < 0 or > MaxFreeScansPerMonth)
            return $"freeScansPerMonth must be between 0 and {MaxFreeScansPerMonth}.";
        return null;
    }

    /// <summary>Applies an admin's change. Returns true when the price changed, so the old plan no longer applies.</summary>
    public bool Change(bool enabled, long priceMinor, string currency, int freeScansPerMonth, string adminUserId, DateTimeOffset now)
    {
        var error = Validate(priceMinor, currency, freeScansPerMonth);
        if (error is not null) throw new ArgumentException(error);

        var priceChanged = priceMinor != PriceMinor || currency != Currency;
        Enabled = enabled;
        PriceMinor = priceMinor;
        Currency = currency;
        FreeScansPerMonth = freeScansPerMonth;
        if (priceChanged) ProviderPlanCode = null;
        UpdatedAtUtc = now;
        UpdatedByUserId = adminUserId;
        return priceChanged;
    }

    public void UsePlan(string planCode) => ProviderPlanCode = planCode;
}

/// <summary>Our view of a subscription. <see cref="PremiumSubscription.IsPremium"/> never depends on it alone.</summary>
public enum SubscriptionStatus
{
    None,
    Pending,
    Active,
    NonRenewing,
    PastDue,
    Ended
}

/// <summary>
/// One customer's TailorFit Premium (one row per customer, reused when they subscribe again). Whether they are Premium
/// comes from money actually received: every verified charge pays for one month from when it arrived
/// (<see cref="PaidThroughUtc"/>). The provider's own status only decides whether renewal is on and how long to wait
/// for a late renewal.
/// </summary>
public sealed class PremiumSubscription
{
    /// <summary>How long Premium lasts past the paid month while the provider is still trying to renew it.</summary>
    public static readonly TimeSpan RenewalGrace = TimeSpan.FromDays(3);

    public const int MaxCodeLength = 64;

    private PremiumSubscription() { }

    public string Id { get; private set; } = $"SUB-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public string Provider { get; private set; } = string.Empty;

    /// <summary>The reference of the latest checkout we started, until it is paid or replaced.</summary>
    public string? PendingCheckoutReference { get; private set; }

    public DateTimeOffset? PendingCheckoutAtUtc { get; private set; }

    /// <summary>A checkout nobody paid within this long is forgotten (Paystack keeps it as "abandoned").</summary>
    public static readonly TimeSpan CheckoutLifetime = TimeSpan.FromHours(24);

    /// <summary>The plan of the latest checkout or of the provider subscription.</summary>
    public string? PlanCode { get; private set; }

    public string? ProviderCustomerCode { get; private set; }

    /// <summary>The provider's numeric customer id, used to find their subscriptions.</summary>
    public string? ProviderCustomerId { get; private set; }

    public string? ProviderSubscriptionCode { get; private set; }

    /// <summary>Paystack's email token, needed to cancel. Never returned by the API.</summary>
    public string? ProviderEmailToken { get; private set; }

    /// <summary>The provider's own status at the last sync, for example "active" or "attention".</summary>
    public string? ProviderStatus { get; private set; }

    public DateTimeOffset? NextPaymentAtUtc { get; private set; }
    public DateTimeOffset? PaidThroughUtc { get; private set; }
    public DateTimeOffset? LastSyncedAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static PremiumSubscription Create(string userId, string provider, DateTimeOffset now) =>
        new() { UserId = userId, Provider = provider, CreatedAtUtc = now, UpdatedAtUtc = now };

    /// <summary>Renewal is on at the provider.</summary>
    public bool RenewsAutomatically => ProviderStatus is "active" or "attention";

    public bool IsPremium(DateTimeOffset now) =>
        PaidThroughUtc is { } paid && now < paid + (RenewsAutomatically ? RenewalGrace : TimeSpan.Zero);

    public DateTimeOffset? PremiumUntil =>
        PaidThroughUtc is { } paid ? paid + (RenewsAutomatically ? RenewalGrace : TimeSpan.Zero) : null;

    public SubscriptionStatus Status(DateTimeOffset now)
    {
        var premium = IsPremium(now);
        if (premium && ProviderStatus == "attention" && PaidThroughUtc <= now) return SubscriptionStatus.PastDue;
        if (premium && RenewsAutomatically) return SubscriptionStatus.Active;
        if (premium) return SubscriptionStatus.NonRenewing;
        if (PendingCheckoutReference is not null) return SubscriptionStatus.Pending;
        return PaidThroughUtc is null ? SubscriptionStatus.None : SubscriptionStatus.Ended;
    }

    public void StartCheckout(string reference, string planCode, DateTimeOffset now)
    {
        PendingCheckoutReference = reference;
        PendingCheckoutAtUtc = now;
        PlanCode = planCode;
        UpdatedAtUtc = now;
    }

    public void ClearPendingCheckout(DateTimeOffset now)
    {
        PendingCheckoutReference = null;
        PendingCheckoutAtUtc = null;
        UpdatedAtUtc = now;
    }

    public bool PendingCheckoutExpired(DateTimeOffset now) =>
        PendingCheckoutAtUtc is { } at && now - at > CheckoutLifetime;

    public void LinkCustomer(string? customerCode, string? customerId, DateTimeOffset now)
    {
        if (!string.IsNullOrWhiteSpace(customerCode)) ProviderCustomerCode = customerCode;
        if (!string.IsNullOrWhiteSpace(customerId)) ProviderCustomerId = customerId;
        UpdatedAtUtc = now;
    }

    /// <summary>A verified charge: Premium is paid for one more month, from now or from the end of the paid month.</summary>
    public DateTimeOffset RecordCharge(DateTimeOffset paidAt, string? reference, DateTimeOffset now)
    {
        var from = PaidThroughUtc is { } through && through > paidAt ? through : paidAt;
        PaidThroughUtc = from.AddMonths(1);
        if (reference is not null && reference == PendingCheckoutReference)
        {
            PendingCheckoutReference = null;
            PendingCheckoutAtUtc = null;
        }
        UpdatedAtUtc = now;
        return PaidThroughUtc.Value;
    }

    /// <summary>What the provider says about the subscription itself.</summary>
    public void Sync(string code, string? planCode, string status, string? emailToken, DateTimeOffset? nextPaymentAt, DateTimeOffset now)
    {
        ProviderSubscriptionCode = code;
        if (!string.IsNullOrWhiteSpace(planCode)) PlanCode = planCode;
        ProviderStatus = status;
        if (!string.IsNullOrWhiteSpace(emailToken)) ProviderEmailToken = emailToken;
        NextPaymentAtUtc = status is "active" or "attention" ? nextPaymentAt : null;
        LastSyncedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void Touch(DateTimeOffset now) => LastSyncedAtUtc = now;
}

/// <summary>One verified Premium charge: the first payment or a monthly renewal. The reference is unique.</summary>
public sealed class SubscriptionCharge
{
    private SubscriptionCharge() { }

    public string Id { get; private set; } = $"SCH-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string SubscriptionId { get; private set; } = string.Empty;
    public string UserId { get; private set; } = string.Empty;
    public string Provider { get; private set; } = string.Empty;
    public string Reference { get; private set; } = string.Empty;
    public string? ProviderTransactionId { get; private set; }
    public string? PlanCode { get; private set; }
    public long AmountMinor { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public DateTimeOffset PaidAtUtc { get; private set; }
    public DateTimeOffset PaidThroughUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public static SubscriptionCharge Record(
        PremiumSubscription subscription, string reference, string? providerTransactionId, string? planCode, long amountMinor,
        string currency, DateTimeOffset paidAt, DateTimeOffset paidThrough, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A charge must be for more than zero.");
        return new SubscriptionCharge
        {
            SubscriptionId = subscription.Id,
            UserId = subscription.UserId,
            Provider = subscription.Provider,
            Reference = reference,
            ProviderTransactionId = providerTransactionId,
            PlanCode = planCode,
            AmountMinor = amountMinor,
            Currency = currency,
            PaidAtUtc = paidAt,
            PaidThroughUtc = paidThrough,
            CreatedAtUtc = now
        };
    }
}
