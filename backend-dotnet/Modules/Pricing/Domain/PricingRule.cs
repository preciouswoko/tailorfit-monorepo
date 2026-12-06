namespace TailorFit.Modules.Pricing.Domain;

/// <summary>
/// One commission and/or rider-fee setting, global or for one user, applying from <see cref="EffectiveFromUtc"/> until
/// retired. Rules are never edited: a change is a new rule, and retiring records who and why, so the table is its own
/// audit trail. Orders copy the resolved values at checkout, so later rules never alter past orders.
/// </summary>
public sealed class PricingRule
{
    public const int MaxBasisPoints = 10_000;
    public const int MaxReasonLength = 500;
    public const string DefaultCurrency = "NGN";

    private PricingRule() { }

    public string Id { get; private set; } = $"PRC-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public PricingScope Scope { get; private set; }

    /// <summary>The customer, tailor or rider the override is for; null for Global.</summary>
    public string? SubjectUserId { get; private set; }

    /// <summary>TailorFit's share of the order price in basis points (2000 = 20%); the tailor gets the rest.</summary>
    public int? CommissionBps { get; private set; }

    /// <summary>The delivery fee per leg, in minor units of <see cref="Currency"/> (kobo for NGN).</summary>
    public long? RiderFeePerLegMinor { get; private set; }

    /// <summary>TailorFit's share of each delivery fee in basis points (1000 = 10%); the rider gets the rest.</summary>
    public int? RiderCommissionBps { get; private set; }

    /// <summary>
    /// A customer-facing service fee as basis points of the garment price (250 = 2.5%), VAT-inclusive like every
    /// customer price. Unset everywhere means no service fee.
    /// </summary>
    public int? CustomerServiceFeeBps { get; private set; }

    public string Currency { get; private set; } = DefaultCurrency;
    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string CreatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? RetiredAtUtc { get; private set; }
    public string? RetiredByUserId { get; private set; }
    public string? RetiredReason { get; private set; }

    public bool IsRetired => RetiredAtUtc is not null;

    public bool AppliesAt(DateTimeOffset at) => EffectiveFromUtc <= at && (RetiredAtUtc is null || RetiredAtUtc > at);

    public static PricingRule Create(PricingRuleDraft draft, string createdByUserId, DateTimeOffset now)
    {
        var problem = draft.Validate();
        if (problem is not null) throw new ArgumentException(problem, nameof(draft));

        return new PricingRule
        {
            Scope = draft.Scope,
            SubjectUserId = draft.SubjectUserId,
            CommissionBps = draft.CommissionBps,
            RiderFeePerLegMinor = draft.RiderFeePerLegMinor,
            RiderCommissionBps = draft.RiderCommissionBps,
            CustomerServiceFeeBps = draft.CustomerServiceFeeBps,
            EffectiveFromUtc = draft.EffectiveFromUtc,
            Reason = draft.Reason.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = now
        };
    }

    /// <summary>Stops the rule applying from <paramref name="now"/>. Global rules are replaced, never retired.</summary>
    public void Retire(string byUserId, string reason, DateTimeOffset now)
    {
        if (Scope == PricingScope.Global) throw new InvalidOperationException("Global rules are replaced by a newer rule, not retired.");
        if (IsRetired) throw new InvalidOperationException("Rule is already retired.");
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));

        RetiredAtUtc = now;
        RetiredByUserId = byUserId;
        RetiredReason = reason.Trim();
    }
}

/// <summary>
/// Global applies to everyone and can set any value. Customer overrides can set the tailor commission, the delivery
/// fee and the service fee (for example a promotion); Tailor overrides set the tailor commission and the service fee;
/// Rider overrides set the delivery fee and the rider commission.
/// </summary>
public enum PricingScope
{
    Global,
    Customer,
    Tailor,
    Rider
}

/// <summary>A proposed rule, before it is saved.</summary>
public sealed record PricingRuleDraft(
    PricingScope Scope,
    string? SubjectUserId,
    int? CommissionBps,
    long? RiderFeePerLegMinor,
    int? RiderCommissionBps,
    DateTimeOffset EffectiveFromUtc,
    string Reason,
    int? CustomerServiceFeeBps = null)
{
    /// <summary>A service fee above 20% of the garment is almost certainly a typo.</summary>
    public const int MaxServiceFeeBps = 2_000;

    public static bool IsValidReason(string? reason) =>
        !string.IsNullOrWhiteSpace(reason) && reason.Trim().Length <= PricingRule.MaxReasonLength;

    /// <summary>Returns the first rule this violates, or null when valid.</summary>
    public string? Validate()
    {
        if ((Scope == PricingScope.Global) != (SubjectUserId is null))
            return "subjectUserId is required for Customer, Tailor and Rider rules and must be empty for Global.";
        if (CommissionBps is null && RiderFeePerLegMinor is null && RiderCommissionBps is null && CustomerServiceFeeBps is null)
            return "Set at least one of commissionBps, riderFeePerLegMinor, riderCommissionBps and customerServiceFeeBps.";
        if (CustomerServiceFeeBps is < 0 or > MaxServiceFeeBps)
            return $"customerServiceFeeBps must be between 0 and {MaxServiceFeeBps}.";
        if (CommissionBps is < 0 or > PricingRule.MaxBasisPoints)
            return $"commissionBps must be between 0 and {PricingRule.MaxBasisPoints}.";
        if (RiderCommissionBps is < 0 or > PricingRule.MaxBasisPoints)
            return $"riderCommissionBps must be between 0 and {PricingRule.MaxBasisPoints}.";
        if (RiderFeePerLegMinor is < 0)
            return "riderFeePerLegMinor cannot be negative.";
        if (Scope == PricingScope.Tailor && (RiderFeePerLegMinor is not null || RiderCommissionBps is not null))
            return "Tailor rules set commissionBps and customerServiceFeeBps only.";
        if (Scope == PricingScope.Rider && (CommissionBps is not null || CustomerServiceFeeBps is not null))
            return "Rider rules set riderFeePerLegMinor and riderCommissionBps only.";
        if (Scope == PricingScope.Customer && RiderCommissionBps is not null)
            return "Customer rules can't change the rider commission.";
        if (!IsValidReason(Reason))
            return $"reason is required and at most {PricingRule.MaxReasonLength} characters.";
        return null;
    }
}
