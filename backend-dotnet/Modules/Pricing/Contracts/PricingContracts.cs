namespace TailorFit.Modules.Pricing.Contracts;

/// <summary>
/// A new rule. <see cref="Scope"/> is Global, Customer, Tailor or Rider. <see cref="CommissionBps"/> is TailorFit's
/// share in basis points (2000 = 20%). <see cref="RiderFeePerLegMinor"/> is in minor units (kobo). Omitting
/// <see cref="EffectiveFromUtc"/> means now; it can be in the future but not the past.
/// </summary>
public record CreatePricingRuleRequest(
    string Scope,
    string? SubjectUserId,
    int? CommissionBps,
    long? RiderFeePerLegMinor,
    DateTimeOffset? EffectiveFromUtc,
    string Reason);

public record RetirePricingRuleRequest(string Reason);

public record PricingRuleResponse(
    string RuleId,
    string Scope,
    string? SubjectUserId,
    int? CommissionBps,
    long? RiderFeePerLegMinor,
    string Currency,
    DateTimeOffset EffectiveFromUtc,
    string Reason,
    string CreatedByUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RetiredAtUtc,
    string? RetiredByUserId,
    string? RetiredReason);

/// <summary>
/// The values that apply to one order at one moment. Orders store this at checkout (T16) and never re-resolve,
/// so later rule changes don't alter past orders. The rule ids show which rules were used.
/// </summary>
public record PricingSnapshot(
    int CommissionBps,
    int TailorShareBps,
    long RiderFeePerLegMinor,
    string Currency,
    string CommissionRuleId,
    string RiderFeeRuleId,
    DateTimeOffset ResolvedAtUtc);

/// <summary>For orders (T16) and dispatch (T20): the commission split and rider fee for the people on an order.</summary>
public interface IPricingRules
{
    /// <param name="riderUserId">Null at checkout; pass the assigned rider when pricing a delivery leg.</param>
    /// <param name="at">Defaults to now.</param>
    Task<PricingSnapshot> ResolveAsync(
        string customerUserId, string tailorUserId, string? riderUserId = null, DateTimeOffset? at = null, CancellationToken ct = default);
}
