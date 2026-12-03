using TailorFit.Modules.Pricing.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class PricingResolverTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly PricingParties Parties = new("CUS", "TLR", "RDR");

    private static PricingRule Rule(PricingScope scope, string? subject, int? bps, long? fee, DateTimeOffset? from = null, int? riderBps = null) =>
        PricingRule.Create(new PricingRuleDraft(scope, subject, bps, fee, riderBps, from ?? Now.AddDays(-30), "reason"), "ADMIN", Now.AddDays(-30));

    private static readonly PricingRule Global = Rule(PricingScope.Global, null, 2000, 200_000, DateTimeOffset.UnixEpoch, riderBps: 1000);

    [Fact]
    public void Global_applies_when_nothing_else_does()
    {
        var resolved = PricingResolver.Resolve([Global, Rule(PricingScope.Tailor, "OTHER", 1000, null)], Parties, Now);

        Assert.Same(Global, resolved.Commission);
        Assert.Same(Global, resolved.RiderFee);
        Assert.Same(Global, resolved.RiderCommission);
    }

    [Fact]
    public void A_rider_override_can_change_the_rider_commission_and_a_customer_override_cannot()
    {
        var rider = Rule(PricingScope.Rider, "RDR", null, null, riderBps: 500);

        Assert.Same(rider, PricingResolver.Resolve([Global, rider], Parties, Now).RiderCommission);
        Assert.NotNull(new PricingRuleDraft(PricingScope.Customer, "CUS", null, null, 500, Now, "r").Validate());
    }

    [Fact]
    public void Each_value_takes_its_own_most_specific_rule()
    {
        var tailor = Rule(PricingScope.Tailor, "TLR", 1500, null);
        var rider = Rule(PricingScope.Rider, "RDR", null, 300_000);
        var customerFeeOnly = Rule(PricingScope.Customer, "CUS", null, 0);

        var resolved = PricingResolver.Resolve([Global, tailor, rider, customerFeeOnly], Parties, Now);

        Assert.Same(tailor, resolved.Commission);
        Assert.Same(customerFeeOnly, resolved.RiderFee);
    }

    [Fact]
    public void Rider_rules_are_ignored_until_a_rider_is_known()
    {
        var rider = Rule(PricingScope.Rider, "RDR", null, 300_000);

        Assert.Same(Global, PricingResolver.Resolve([Global, rider], Parties with { RiderUserId = null }, Now).RiderFee);
    }

    [Fact]
    public void The_latest_rule_already_in_effect_wins_and_retired_rules_stop_at_retirement()
    {
        var older = Rule(PricingScope.Tailor, "TLR", 1500, null, Now.AddDays(-10));
        var newer = Rule(PricingScope.Tailor, "TLR", 1400, null, Now.AddDays(-1));
        var future = Rule(PricingScope.Tailor, "TLR", 1000, null, Now.AddDays(5));
        newer.Retire("ADMIN", "ended", Now.AddHours(-1));

        Assert.Same(older, PricingResolver.Resolve([Global, older, newer, future], Parties, Now).Commission);
        Assert.Same(newer, PricingResolver.Resolve([Global, older, newer, future], Parties, Now.AddHours(-2)).Commission);
        Assert.Same(future, PricingResolver.Resolve([Global, older, newer, future], Parties, Now.AddDays(6)).Commission);
    }

    [Fact]
    public void Without_a_global_rule_resolution_fails_loudly() =>
        Assert.Throws<InvalidOperationException>(() => PricingResolver.Resolve([], Parties, Now));

    [Fact]
    public void Scopes_limit_what_a_rule_may_set()
    {
        Assert.NotNull(new PricingRuleDraft(PricingScope.Tailor, "TLR", null, 100, null, Now, "r").Validate());
        Assert.NotNull(new PricingRuleDraft(PricingScope.Rider, "RDR", 1000, null, null, Now, "r").Validate());
        Assert.NotNull(new PricingRuleDraft(PricingScope.Global, "X", 1000, null, null, Now, "r").Validate());
        Assert.NotNull(new PricingRuleDraft(PricingScope.Customer, null, 1000, null, null, Now, "r").Validate());
        Assert.Null(new PricingRuleDraft(PricingScope.Customer, "CUS", 1000, 0, null, Now, "r").Validate());
        Assert.Throws<InvalidOperationException>(() => Global.Retire("ADMIN", "r", Now));
    }
}
