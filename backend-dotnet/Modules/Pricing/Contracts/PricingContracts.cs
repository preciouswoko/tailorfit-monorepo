namespace TailorFit.Modules.Pricing.Contracts;

/// <summary>
/// A new rule. <see cref="Scope"/> is Global, Customer, Tailor or Rider. <see cref="CommissionBps"/> is TailorFit's
/// share of the order price in basis points (2000 = 20%). <see cref="RiderFeePerLegMinor"/> is the delivery fee per leg
/// in minor units (kobo). <see cref="RiderCommissionBps"/> is TailorFit's share of each delivery fee (1000 = 10%). Omitting
/// <see cref="EffectiveFromUtc"/> means now; it can be in the future but not the past.
/// </summary>
public record CreatePricingRuleRequest(
    string Scope,
    string? SubjectUserId,
    int? CommissionBps,
    long? RiderFeePerLegMinor,
    int? RiderCommissionBps,
    DateTimeOffset? EffectiveFromUtc,
    string Reason,
    int? CustomerServiceFeeBps = null);

public record RetirePricingRuleRequest(string Reason);

public record PricingRuleResponse(
    string RuleId,
    string Scope,
    string? SubjectUserId,
    int? CommissionBps,
    long? RiderFeePerLegMinor,
    int? RiderCommissionBps,
    string Currency,
    DateTimeOffset EffectiveFromUtc,
    string Reason,
    string CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RetiredAtUtc,
    string? RetiredByUserId,
    string? RetiredReason,
    int? CustomerServiceFeeBps);

/// <summary>
/// The values that apply to one order at one moment. Orders store this at checkout (T16) and never re-resolve,
/// so later rule changes don't alter past orders. The rule ids show which rules were used.
/// </summary>
public record PricingSnapshot(
    int CommissionBps,
    int TailorShareBps,
    long RiderFeePerLegMinor,
    int RiderCommissionBps,
    int RiderShareBps,
    string Currency,
    string CommissionRuleId,
    string RiderFeeRuleId,
    string RiderCommissionRuleId,
    DateTimeOffset ResolvedAtUtc,
    int ServiceFeeBps = 0,
    string? ServiceFeeRuleId = null);

/// <summary>For orders (T16) and dispatch (T20): the tailor split, delivery fee and rider split for the people on an order.</summary>
public interface IPricingRules
{
    /// <param name="riderUserId">Null at checkout; pass the assigned rider when pricing a delivery leg.</param>
    /// <param name="at">Defaults to now.</param>
    Task<PricingSnapshot> ResolveAsync(
        string customerUserId, string tailorUserId, string? riderUserId = null, DateTimeOffset? at = null, CancellationToken ct = default);

    /// <summary>
    /// What the customer pays for an order, line by line, tax-inclusive, with the tax in each line and the rules used.
    /// Orders store the result, so later rule changes never alter a placed order.
    /// </summary>
    Task<CheckoutQuote> QuoteAsync(CheckoutQuoteRequest request, CancellationToken ct = default);
}

/// <param name="DeliveryLegs">Rider trips the customer pays for: delivery, plus fabric pickup when there is one.</param>
/// <param name="CountryCode">The delivery address country, which decides the tax.</param>
public record CheckoutQuoteRequest(
    string CustomerUserId, string TailorUserId, long GarmentMinor, string Currency, int DeliveryLegs, string CountryCode, DateTimeOffset? At = null);

/// <summary>Kind is Garment, Delivery or ServiceFee. AmountMinor already includes TaxMinor.</summary>
public record ChargeLine(string Kind, long AmountMinor, long TaxMinor);

/// <summary>The tax rule used. Null on a quote means the country has no tax rule (no tax).</summary>
public record AppliedTax(string TaxRuleId, string Name, string CountryCode, int RateBps);

public record CheckoutQuote(
    PricingSnapshot Pricing, IReadOnlyList<ChargeLine> Lines, long TotalMinor, long TaxMinor, string Currency, AppliedTax? Tax);

public record CreateTaxRuleRequest(
    string? CountryCode, string? Name, int RateBps, bool AppliesToGarment, bool AppliesToDelivery, bool AppliesToServiceFee,
    DateTimeOffset? EffectiveFromUtc, string? Reason);

public record RetireTaxRuleRequest(string Reason);

public record TaxRuleResponse(
    string TaxRuleId,
    string CountryCode,
    string Name,
    int RateBps,
    bool AppliesToGarment,
    bool AppliesToDelivery,
    bool AppliesToServiceFee,
    DateTimeOffset EffectiveFromUtc,
    string Reason,
    string CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RetiredAtUtc,
    string? RetiredByUserId,
    string? RetiredReason);
