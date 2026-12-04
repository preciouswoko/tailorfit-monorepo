namespace TailorFit.Modules.Pricing.Domain;

/// <summary>Who is on an order. The rider is unknown at checkout and known once a delivery leg is assigned.</summary>
public sealed record PricingParties(string CustomerUserId, string TailorUserId, string? RiderUserId = null);

/// <summary>The rules that won for each value.</summary>
public sealed record ResolvedPricing(PricingRule Commission, PricingRule RiderFee, PricingRule RiderCommission);

/// <summary>
/// Picks, for each value separately, the most specific rule that applies at a moment:
/// tailor commission from Customer, then Tailor, then Global; delivery fee from Customer, then Rider, then Global;
/// rider commission from Rider, then Global.
/// Within a scope the latest effective rule wins.
/// </summary>
public static class PricingResolver
{
    private static readonly PricingScope[] CommissionOrder = [PricingScope.Customer, PricingScope.Tailor, PricingScope.Global];
    private static readonly PricingScope[] RiderFeeOrder = [PricingScope.Customer, PricingScope.Rider, PricingScope.Global];
    private static readonly PricingScope[] RiderCommissionOrder = [PricingScope.Rider, PricingScope.Global];

    public static ResolvedPricing Resolve(IEnumerable<PricingRule> rules, PricingParties parties, DateTimeOffset at)
    {
        var candidates = rules.Where(r => r.AppliesAt(at) && IsFor(r, parties)).ToList();

        return new ResolvedPricing(
            Pick(candidates, CommissionOrder, r => r.CommissionBps is not null, "commission"),
            Pick(candidates, RiderFeeOrder, r => r.RiderFeePerLegMinor is not null, "rider fee"),
            Pick(candidates, RiderCommissionOrder, r => r.RiderCommissionBps is not null, "rider commission"));
    }

    private static bool IsFor(PricingRule rule, PricingParties parties) => rule.Scope switch
    {
        PricingScope.Global => true,
        PricingScope.Customer => rule.SubjectUserId == parties.CustomerUserId,
        PricingScope.Tailor => rule.SubjectUserId == parties.TailorUserId,
        PricingScope.Rider => parties.RiderUserId is not null && rule.SubjectUserId == parties.RiderUserId,
        _ => false
    };

    private static PricingRule Pick(List<PricingRule> candidates, PricingScope[] order, Func<PricingRule, bool> sets, string what)
    {
        foreach (var scope in order)
        {
            var winner = candidates
                .Where(r => r.Scope == scope && sets(r))
                .OrderByDescending(r => r.EffectiveFromUtc)
                .ThenByDescending(r => r.CreatedAtUtc)
                .FirstOrDefault();
            if (winner is not null) return winner;
        }

        throw new InvalidOperationException($"No global {what} rule applies; the default rules are seeded at startup.");
    }
}
