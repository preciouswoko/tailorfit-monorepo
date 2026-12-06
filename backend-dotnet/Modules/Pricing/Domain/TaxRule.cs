namespace TailorFit.Modules.Pricing.Domain;

/// <summary>
/// A sales tax (VAT, GST) for one country from <see cref="EffectiveFromUtc"/>. Customer prices are always tax-inclusive:
/// the tax is the part of each price already inside it, never added on top. Each kind of charge can be taxed or exempt,
/// because countries treat goods, delivery and service fees differently. Rules are never edited: a new rate is a new
/// rule, and the latest effective one wins. Orders copy the rule when placed, so later rules never change them.
/// </summary>
public sealed class TaxRule
{
    public const int MaxRateBps = 5_000;
    public const int MaxNameLength = 32;

    private TaxRule() { }

    public string Id { get; private set; } = $"TAX-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

    /// <summary>ISO 3166-1 alpha-2 country of the delivery address (where the customer receives the garment).</summary>
    public string CountryCode { get; private set; } = string.Empty;

    /// <summary>What the tax is called on receipts and in the ledger, for example "VAT".</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>The rate in basis points (750 = 7.5%).</summary>
    public int RateBps { get; private set; }

    public bool AppliesToGarment { get; private set; }
    public bool AppliesToDelivery { get; private set; }
    public bool AppliesToServiceFee { get; private set; }

    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string CreatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? RetiredAtUtc { get; private set; }
    public string? RetiredByUserId { get; private set; }
    public string? RetiredReason { get; private set; }

    public bool IsRetired => RetiredAtUtc is not null;

    public bool AppliesAt(DateTimeOffset at) => EffectiveFromUtc <= at && (RetiredAtUtc is null || RetiredAtUtc > at);

    public bool Taxes(ChargeKind kind) => kind switch
    {
        ChargeKind.Garment => AppliesToGarment,
        ChargeKind.Delivery => AppliesToDelivery,
        ChargeKind.ServiceFee => AppliesToServiceFee,
        _ => false
    };

    public static TaxRule Create(TaxRuleDraft draft, string createdByUserId, DateTimeOffset now)
    {
        var problem = draft.Validate();
        if (problem is not null) throw new ArgumentException(problem, nameof(draft));
        return new TaxRule
        {
            CountryCode = draft.CountryCode.Trim().ToUpperInvariant(),
            Name = draft.Name.Trim(),
            RateBps = draft.RateBps,
            AppliesToGarment = draft.AppliesToGarment,
            AppliesToDelivery = draft.AppliesToDelivery,
            AppliesToServiceFee = draft.AppliesToServiceFee,
            EffectiveFromUtc = draft.EffectiveFromUtc,
            Reason = draft.Reason.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = now
        };
    }

    public void Retire(string byUserId, string reason, DateTimeOffset now)
    {
        if (IsRetired) throw new InvalidOperationException("Tax rule is already retired.");
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        RetiredAtUtc = now;
        RetiredByUserId = byUserId;
        RetiredReason = reason.Trim();
    }

    /// <summary>The rule in force for a country at a moment: the latest effective one that isn't retired, or null.</summary>
    public static TaxRule? Resolve(IEnumerable<TaxRule> rules, string countryCode, DateTimeOffset at) =>
        rules.Where(r => r.CountryCode == countryCode && r.AppliesAt(at))
            .OrderByDescending(r => r.EffectiveFromUtc)
            .ThenByDescending(r => r.CreatedAtUtc)
            .FirstOrDefault();
}

public sealed record TaxRuleDraft(
    string CountryCode, string Name, int RateBps, bool AppliesToGarment, bool AppliesToDelivery, bool AppliesToServiceFee,
    DateTimeOffset EffectiveFromUtc, string Reason)
{
    public string? Validate()
    {
        if (CountryCode is null || CountryCode.Trim().Length != 2 || !CountryCode.Trim().All(char.IsAsciiLetter))
            return "countryCode must be a 2-letter country code.";
        if (string.IsNullOrWhiteSpace(Name) || Name.Trim().Length > TaxRule.MaxNameLength || !Name.Trim().All(c => char.IsAsciiLetterOrDigit(c) || c == ' '))
            return $"name is required, letters, digits and spaces only, at most {TaxRule.MaxNameLength} characters.";
        if (RateBps is < 0 or > TaxRule.MaxRateBps)
            return $"rateBps must be between 0 and {TaxRule.MaxRateBps}.";
        if (!PricingRuleDraft.IsValidReason(Reason))
            return $"reason is required and at most {PricingRule.MaxReasonLength} characters.";
        return null;
    }
}
