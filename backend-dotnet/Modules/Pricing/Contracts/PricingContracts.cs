using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Pricing.Contracts;

/// <summary>
/// A new rule. <see cref="Scope"/> is Global, Customer, Tailor or Rider. <see cref="CommissionBps"/> is TailorFit's
/// share of the order price in basis points (2000 = 20%). <see cref="RiderFeePerLegMinor"/> on a Customer rule fixes
/// that customer's delivery fee per trip in minor units (kobo), for example 0 for free delivery; everyone else pays the
/// distance-based delivery tariff. <see cref="RiderCommissionBps"/> is TailorFit's share of each trip fee (1000 = 10%);
/// the rider gets the rest when the trip is completed. Omitting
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
    /// <remarks>Fails with a validation error when TailorFit has no delivery tariff for the place and currency.</remarks>
    Task<Result<CheckoutQuote>> QuoteAsync(CheckoutQuoteRequest request, CancellationToken ct = default);

}

/// <param name="CountryCode">The delivery address country, which decides the tax and the delivery tariff.</param>
/// <param name="Delivery">The rider trips the customer pays for; null when the customer collects from the tailor.</param>
/// <param name="VoucherCode">A voucher to take off; a code this customer can't use fails the quote with the reason.</param>
public record CheckoutQuoteRequest(
    string CustomerUserId, string TailorUserId, long GarmentMinor, string Currency, string CountryCode, DeliveryQuoteRequest? Delivery,
    DateTimeOffset? At = null, string? VoucherCode = null);

/// <param name="City">The delivery address city: a city tariff beats the country one.</param>
/// <param name="DeliveryMeters">Road distance from the tailor to the customer.</param>
/// <param name="MaterialPickupMeters">Road distance from the customer's fabric to the tailor, when a rider collects it.</param>
/// <param name="Express">Adds the express fee to the garment delivery.</param>
public record DeliveryQuoteRequest(string City, long DeliveryMeters, long? MaterialPickupMeters, bool Express);

/// <summary>
/// One trip. Kind is Delivery (tailor to customer) or MaterialPickup (fabric to tailor). The parts add up to
/// <see cref="TotalMinor"/>, what the customer pays. <see cref="RiderBasisMinor"/> is the trip's tariff fee, which the
/// rider's share is taken from even when the customer pays less or nothing (TailorFit covers the difference).
/// <see cref="FreeTrip"/> is Monthly or Grant when the trip is one of the customer's free trips.
/// </summary>
public record DeliveryTripQuote(
    string Kind, long DistanceMeters, long BaseMinor, long DistanceFeeMinor, long HandlingMinor, long ExpressMinor, long LongDistanceMinor,
    long TotalMinor, long RiderBasisMinor, string? FreeTrip = null);

/// <summary>
/// The delivery part of a checkout. <see cref="TariffId"/> is the tariff used; <see cref="FixedFeeRuleId"/> is set
/// when a customer override fixes the fee per trip (for example free delivery). <see cref="TotalMinor"/> is the trip
/// fees; <see cref="ExtrasBufferMinor"/> is held on top for delivery extras and refunded when unused.
/// </summary>
public record DeliveryQuote(
    string? TariffId, string? FixedFeeRuleId, IReadOnlyList<DeliveryTripQuote> Trips, long TotalMinor, long ExtrasBufferMinor);

/// <summary>
/// Kind is Garment, Delivery, ServiceFee, DeliveryExtras or Discount (a voucher; both amounts are negative). AmountMinor
/// already includes TaxMinor.
/// </summary>
public record ChargeLine(string Kind, long AmountMinor, long TaxMinor);

/// <summary>The tax rule used. Null on a quote means the country has no tax rule (no tax).</summary>
public record AppliedTax(string TaxRuleId, string Name, string CountryCode, int RateBps);

public record CheckoutQuote(
    PricingSnapshot Pricing, IReadOnlyList<ChargeLine> Lines, long TotalMinor, long TaxMinor, string Currency, AppliedTax? Tax,
    DeliveryQuote? Delivery = null, AppliedVoucher? Voucher = null);

/// <summary>
/// A delivery tariff. Empty countryCode is the global tariff; a city needs its country. Amounts are in minor units of
/// <see cref="Currency"/>. Customer fee per trip = baseFee + km × perKm + handlingFee (+ expressFee) (+ longDistanceFee
/// past longDistanceFromKm), VAT-inclusive. extrasBufferMinor is held once per delivered order for rider extras and
/// refunded when unused. The rider earns their commission share of each trip fee (90% by default).
/// </summary>
public record CreateDeliveryTariffRequest(
    string? CountryCode,
    string? City,
    string? Currency,
    long BaseFeeMinor,
    long PerKmMinor,
    long HandlingFeeMinor,
    long ExpressFeeMinor,
    int? LongDistanceFromKm,
    long LongDistanceFeeMinor,
    long ExtrasBufferMinor,
    DateTimeOffset? EffectiveFromUtc,
    string? Reason);

public record RetireDeliveryTariffRequest(string Reason);

/// <summary>Platform delivery switches. ExtrasBufferEnabled off means new checkouts hold no extras buffer.</summary>
public record DeliverySettingsResponse(
    bool ExtrasBufferEnabled, DateTimeOffset? UpdatedAtUtc, string? UpdatedByUserId, string? Reason, int FreeTripsPerMonth);

/// <summary>Change one or both switches; leave a value out to keep it.</summary>
public record UpdateDeliverySettingsRequest(bool? ExtrasBufferEnabled, string? Reason, int? FreeTripsPerMonth = null);

/// <summary>
/// Free trips at checkout. Staging marks the trips a quote made free as used, in the caller's unit of work, so they are
/// saved with the order or not at all; a clash with another checkout makes that save fail. Cancelling an order gives
/// its free trips back.
/// </summary>
public interface IFreeTrips
{
    Task<Result<bool>> StageAsync(string customerUserId, string orderId, IReadOnlyList<DeliveryTripQuote> trips, CancellationToken ct = default);

    Task ReleaseAsync(string orderId, CancellationToken ct = default);
}

/// <summary>The signed-in customer's free trips: this month's allowance and trips an admin gave them.</summary>
public record FreeTripsBalanceResponse(
    int MonthlyAllowance, int MonthlyUsed, int MonthlyLeft, int GrantedLeft, int TotalLeft, IReadOnlyList<FreeTripGrantSummary> Grants);

public record FreeTripGrantSummary(string GrantId, int TripsLeft, DateTimeOffset? ExpiresAtUtc);

/// <summary>Give a customer free trips. <paramref name="ExpiresAtUtc"/> is optional and must be in the future.</summary>
public record GrantFreeTripsRequest(string? CustomerUserId, int? Trips, string? Reason, DateTimeOffset? ExpiresAtUtc);

public record RevokeFreeTripGrantRequest(string? Reason);

public record FreeTripGrantResponse(
    string GrantId, string CustomerUserId, int Trips, int Remaining, string Reason, string GrantedByUserId, DateTimeOffset GrantedAtUtc,
    DateTimeOffset? ExpiresAtUtc, DateTimeOffset? RevokedAtUtc, string? RevokedByUserId, string? RevokeReason);

public record DeliveryTariffResponse(
    string TariffId,
    string Scope,
    string? CountryCode,
    string? City,
    string Currency,
    long BaseFeeMinor,
    long PerKmMinor,
    long HandlingFeeMinor,
    long ExpressFeeMinor,
    int? LongDistanceFromKm,
    long LongDistanceFeeMinor,
    long ExtrasBufferMinor,
    DateTimeOffset EffectiveFromUtc,
    string Reason,
    string CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RetiredAtUtc,
    string? RetiredByUserId,
    string? RetiredReason);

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
