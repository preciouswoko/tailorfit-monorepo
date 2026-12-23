using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Payments.Domain;
using TailorFit.Modules.Pricing.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Discount codes: who pays, how much comes off, and who can use one.</summary>
public class VoucherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);
    private static readonly VoucherTailor Tailor = new("TLR-1", "tlr");

    private static VoucherDraft Percent(int bps, long? most = null, int? maxUses = null, DateTimeOffset? expires = null) =>
        new(" welcome-10 ", "Welcome offer", VoucherKind.Percent, bps, null, most, 0, Now, expires, maxUses, 1, true, "Launch");

    private static VoucherDraft Amount(long minor) =>
        new("SAVE5", "Money off", VoucherKind.Amount, null, minor, null, 0, Now, null, null, 1, false, "Launch");

    private static TaxRule Vat() =>
        TaxRule.Create(new TaxRuleDraft("NG", "VAT", 750, true, true, true, DateTimeOffset.UnixEpoch, "test"), "admin", Now);

    [Fact]
    public void A_percentage_comes_off_the_garment_price_up_to_its_maximum()
    {
        var totals = CheckoutCalculator.Calculate(50_000_00, 4_600_00, 0, null);

        Assert.Equal(5_000_00, VoucherDiscount.Calculate(Voucher.Create(Percent(1_000), "adm", Now), totals, 8_000));
        Assert.Equal(3_000_00, VoucherDiscount.Calculate(Voucher.Create(Percent(1_000, most: 3_000_00), "adm", Now), totals, 8_000));
        Assert.Equal("WELCOME-10", Voucher.Create(Percent(1_000), "adm", Now).Code);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_TailorFit_code_never_takes_more_than_TailorFits_fee_so_the_tailor_is_paid_in_full(bool taxed)
    {
        var tax = taxed ? Vat() : null;
        var totals = CheckoutCalculator.Calculate(20_000_00, 4_600_00, 250, tax, 2_000_00);
        var discount = VoucherDiscount.Calculate(Voucher.Create(Amount(15_000_00), "adm", Now), totals, 8_000);
        var garment = totals.Lines.Single(l => l.Kind == ChargeKind.Garment);
        var garmentNet = garment.AmountMinor - garment.TaxMinor;
        var paid = CheckoutCalculator.WithDiscount(totals, discount, tax);
        var delivery = totals.Lines.Single(l => l.Kind == ChargeKind.Delivery);

        // Riders take all the delivery money; the tailor's full share and the customer's buffer are still there.
        var left = paid.TotalMinor - paid.TaxMinor - (delivery.AmountMinor - delivery.TaxMinor);
        var (extras, tailor, revenue) = EscrowRelease.Split(left, garmentNet, 8_000, 2_000_00);
        Assert.Equal((2_000_00, EscrowRelease.Share(garmentNet, 8_000)), (extras, tailor));
        Assert.InRange(revenue, 0, garmentNet);
    }

    [Fact]
    public void A_tailors_code_comes_out_of_the_tailors_share_and_TailorFit_keeps_its_fee()
    {
        var totals = CheckoutCalculator.Calculate(50_000_00, 0, 0, null);
        var discount = VoucherDiscount.Calculate(Voucher.Create(Amount(10_000_00), "tlr", Now, Tailor), totals, 8_000);
        var paid = CheckoutCalculator.WithDiscount(totals, discount, null);

        Assert.Equal(40_000_00, paid.TotalMinor);
        var advance = EscrowRelease.TailorAdvance(50_000_00, 8_000, 7_000, paid.TotalMinor, 0, discount);
        Assert.Equal(21_000_00, advance);   // 70% of (40,000 - 10,000)
        var (_, balance, revenue) = EscrowRelease.Split(paid.TotalMinor - advance, 50_000_00, 8_000, 0, advance, discount);
        Assert.Equal((9_000_00, 10_000_00), (balance, revenue));
    }

    [Fact]
    public void A_tailor_can_give_away_at_most_their_share_and_something_is_always_left_to_pay()
    {
        var totals = CheckoutCalculator.Calculate(50_000_00, 0, 0, null);
        var everything = Voucher.Create(Percent(10_000), "tlr", Now, Tailor);

        Assert.Equal(40_000_00, VoucherDiscount.Calculate(everything, totals, 8_000));
        Assert.Equal(50_000_00 - VoucherDiscount.MinPayableMinor, VoucherDiscount.Calculate(everything, totals, 10_000));
        Assert.Equal(0, VoucherDiscount.Calculate(Voucher.Create(Percent(1_000), "adm", Now), totals, 10_000));
    }

    [Fact]
    public void A_discount_on_a_taxed_garment_lowers_the_tax_and_the_charges_still_add_up()
    {
        var tax = Vat();
        var paid = CheckoutCalculator.WithDiscount(CheckoutCalculator.Calculate(75_000_00, 0, 0, tax), 7_500_00, tax);

        var line = paid.Lines[^1];
        Assert.Equal((ChargeKind.Discount, -7_500_00L, -52_326L), (line.Kind, line.AmountMinor, line.TaxMinor));
        Assert.Equal(67_500_00, paid.TotalMinor);
        Assert.Equal(paid.TaxMinor, paid.Lines.Sum(l => l.TaxMinor));

        OrderCharges Charges(long total) => new(
            75_000_00, 523_256, 0, 0, 0, 0, 0, total, paid.TaxMinor, "TAX", "VAT", "NG", 750, 0, 7_500_00, 52_326, "VCH-1", "WELCOME");
        Assert.Equal(67_500_00, Charges(67_500_00).Checked().TotalMinor);
        Assert.Throws<InvalidOperationException>(() => Charges(75_000_00).Checked());
    }

    [Fact]
    public void Ended_early_used_up_and_already_used_codes_are_refused()
    {
        var voucher = Voucher.Create(Percent(1_000, maxUses: 1, expires: Now.AddDays(7)), "adm", Now);
        Assert.Null(voucher.RefusalFor(0, Now));
        Assert.Equal(VoucherMessages.AlreadyUsed, voucher.RefusalFor(1, Now));
        Assert.Equal(VoucherMessages.NotStarted, voucher.RefusalFor(0, Now.AddMinutes(-1)));
        Assert.Equal(VoucherMessages.Ended, voucher.RefusalFor(0, Now.AddDays(7)));

        voucher.Take();
        Assert.Equal(VoucherMessages.UsedUp, voucher.RefusalFor(0, Now));
        voucher.GiveBack();
        voucher.GiveBack();
        Assert.Equal(1, voucher.Remaining);

        voucher.Stop("adm", "Over", Now);
        Assert.Equal(VoucherMessages.Ended, voucher.RefusalFor(0, Now));
    }

    [Fact]
    public void Bad_drafts_are_refused()
    {
        VoucherDraft[] bad =
        [
            Percent(1_000) with { Code = "ab" },
            Percent(1_000) with { Code = "HAS SPACE" },
            Percent(1_000) with { Description = " " },
            Percent(0),
            Percent(10_001),
            Percent(1_000) with { AmountMinor = 5 },
            Percent(1_000) with { ExpiresAtUtc = Now },
            Percent(1_000) with { MaxUses = 0 },
            Percent(1_000) with { MaxUsesPerCustomer = 0 },
            Percent(1_000) with { Reason = null },
            Amount(0),
            Amount(5_00) with { MaxDiscountMinor = 1_00 }
        ];
        Assert.All(bad, d => Assert.NotNull(d.Validate(Now)));
        Assert.Null(Amount(5_00).Validate(Now));
    }
}
