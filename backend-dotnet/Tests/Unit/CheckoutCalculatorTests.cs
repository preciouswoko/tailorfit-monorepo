using TailorFit.Modules.Pricing.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Tax-inclusive checkout: tax is extracted from each line, never added on top.</summary>
public class CheckoutCalculatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    private static TaxRule Vat(string country = "NG", int bps = 750, bool garment = true, bool delivery = true, bool service = true, DateTimeOffset? from = null) =>
        TaxRule.Create(new TaxRuleDraft(country, "VAT", bps, garment, delivery, service, from ?? DateTimeOffset.UnixEpoch, "test"), "admin", Now);

    [Fact]
    public void The_customer_pays_the_displayed_prices_and_the_vat_is_the_part_inside_them()
    {
        var totals = CheckoutCalculator.Calculate(75_000_00, 2_000_00, 1, 0, Vat());

        Assert.Equal(77_000_00, totals.TotalMinor);
        var garment = totals.Lines.Single(l => l.Kind == ChargeKind.Garment);
        var delivery = totals.Lines.Single(l => l.Kind == ChargeKind.Delivery);
        Assert.Equal(523_256, garment.TaxMinor);   // 7,500,000 × 750 ÷ 10,750 = 523,255.81
        Assert.Equal(13_953, delivery.TaxMinor);   // 200,000 × 750 ÷ 10,750 = 13,953.49
        Assert.Equal(537_209, totals.TaxMinor);
        Assert.DoesNotContain(totals.Lines, l => l.Kind == ChargeKind.ServiceFee);
    }

    [Fact]
    public void Exempt_charges_carry_no_tax_and_no_rule_means_no_tax()
    {
        var deliveryExempt = CheckoutCalculator.Calculate(10_000_00, 1_000_00, 2, 0, Vat(delivery: false));
        Assert.Equal(0, deliveryExempt.Lines.Single(l => l.Kind == ChargeKind.Delivery).TaxMinor);
        Assert.Equal(2_000_00, deliveryExempt.Lines.Single(l => l.Kind == ChargeKind.Delivery).AmountMinor);

        var untaxed = CheckoutCalculator.Calculate(10_000_00, 1_000_00, 1, 0, null);
        Assert.Equal(0, untaxed.TaxMinor);
        Assert.Equal(11_000_00, untaxed.TotalMinor);
    }

    [Fact]
    public void A_service_fee_is_a_share_of_the_garment_and_taxed_like_the_rule_says()
    {
        var totals = CheckoutCalculator.Calculate(80_000_00, 0, 0, 250, Vat(bps: 1_000));

        var fee = totals.Lines.Single(l => l.Kind == ChargeKind.ServiceFee);
        Assert.Equal(2_000_00, fee.AmountMinor);
        Assert.Equal(18_182, fee.TaxMinor);          // 200,000 × 1,000 ÷ 11,000 = 18,181.82
        Assert.Equal(82_000_00, totals.TotalMinor);
        Assert.DoesNotContain(totals.Lines, l => l.Kind == ChargeKind.Delivery);
    }

    [Fact]
    public void The_latest_effective_rule_for_the_country_applies()
    {
        var old = Vat(bps: 500);
        var current = Vat(bps: 750, from: Now.AddDays(-1));
        var future = Vat(bps: 1_000, from: Now.AddDays(30));
        var ghana = Vat(country: "GH", bps: 1_500);
        var retired = Vat(bps: 2_000, from: Now.AddHours(-1));
        retired.Retire("admin", "mistake", Now.AddMinutes(-30));

        Assert.Same(current, TaxRule.Resolve([old, current, future, ghana, retired], "NG", Now));
        Assert.Same(future, TaxRule.Resolve([old, current, future], "NG", Now.AddDays(31)));
        Assert.Null(TaxRule.Resolve([old, current], "KE", Now));
    }

    [Theory]
    [InlineData("N", "VAT", 750)]
    [InlineData("NG", "", 750)]
    [InlineData("NG", "V@T", 750)]
    [InlineData("NG", "VAT", -1)]
    [InlineData("NG", "VAT", 5_001)]
    public void Invalid_tax_rules_are_refused(string country, string name, int bps) =>
        Assert.NotNull(new TaxRuleDraft(country, name, bps, true, true, true, Now, "reason").Validate());

    [Fact]
    public void A_customer_service_fee_override_beats_the_global_one_and_none_means_no_fee()
    {
        var global = PricingRule.Create(new PricingRuleDraft(PricingScope.Global, null, 2000, 200_000, 1000, DateTimeOffset.UnixEpoch, "g"), "a", Now);
        var parties = new PricingParties("CUS", "TLR");
        Assert.Null(PricingResolver.Resolve([global], parties, Now).ServiceFee);

        var globalFee = PricingRule.Create(new PricingRuleDraft(PricingScope.Global, null, null, null, null, Now.AddDays(-1), "fee", 300), "a", Now);
        var promo = PricingRule.Create(new PricingRuleDraft(PricingScope.Customer, "CUS", null, null, null, Now.AddDays(-1), "promo", 0), "a", Now);
        Assert.Same(globalFee, PricingResolver.Resolve([global, globalFee], parties, Now).ServiceFee);
        Assert.Same(promo, PricingResolver.Resolve([global, globalFee, promo], parties, Now).ServiceFee);
        Assert.NotNull(new PricingRuleDraft(PricingScope.Rider, "RDR", null, null, null, Now, "r", 100).Validate());
    }
}
