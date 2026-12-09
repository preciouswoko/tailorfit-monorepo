using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T24 money rules: how escrow is shared out, rider pay sources, payout states and postings.</summary>
public class PayoutDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Release_returns_the_extras_buffer_then_pays_the_tailor_share_and_keeps_the_rest()
    {
        // ₦50,000 garment before tax, 80% to the tailor, ₦1,000 extras buffer, ₦60,000 left in escrow.
        var (extras, tailor, revenue) = EscrowRelease.Split(60_000_00, 50_000_00, 8_000, 1_000_00);
        Assert.Equal((1_000_00L, 40_000_00L, 19_000_00L), (extras, tailor, revenue));
    }

    [Fact]
    public void A_partial_refund_comes_out_of_TailorFit_revenue_before_the_tailor_share()
    {
        var (_, tailor, revenue) = EscrowRelease.Split(45_000_00, 50_000_00, 8_000, 0);
        Assert.Equal((40_000_00L, 5_000_00L), (tailor, revenue));

        var (_, cappedTailor, none) = EscrowRelease.Split(30_000_00, 50_000_00, 8_000, 0);
        Assert.Equal((30_000_00L, 0L), (cappedTailor, none));
        Assert.Equal((0L, 0L, 0L), EscrowRelease.Split(0, 50_000_00, 8_000, 1_000_00));
    }

    [Fact]
    public void The_tailor_advance_is_a_set_part_of_their_share_and_completion_pays_the_rest()
    {
        // ₦50,000 garment before tax, 80% share (₦40,000), 70% advance: ₦28,000 now, ₦12,000 on completion.
        Assert.Equal(28_000_00, EscrowRelease.TailorAdvance(50_000_00, 8_000, 7_000, 60_000_00, 1_000_00));
        var (extras, tailor, revenue) = EscrowRelease.Split(60_000_00 - 28_000_00, 50_000_00, 8_000, 1_000_00, 28_000_00);
        Assert.Equal((1_000_00L, 12_000_00L, 19_000_00L), (extras, tailor, revenue));

        // Adjustable: 50% and 0% (advances off, everything on completion).
        Assert.Equal(20_000_00, EscrowRelease.TailorAdvance(50_000_00, 8_000, 5_000, 60_000_00, 0));
        Assert.Equal(0, EscrowRelease.TailorAdvance(50_000_00, 8_000, 0, 60_000_00, 0));
        // Never more than escrow holds beyond the extras buffer.
        Assert.Equal(9_000_00, EscrowRelease.TailorAdvance(50_000_00, 8_000, 7_000, 10_000_00, 1_000_00));
        // An advance never makes the balance negative.
        Assert.Equal((0L, 0L, 5_000_00L), EscrowRelease.Split(5_000_00, 50_000_00, 8_000, 0, 45_000_00));
    }

    [Fact]
    public void The_advance_posting_moves_escrow_to_what_the_tailor_is_owed()
    {
        var posting = LedgerPostings.TailorAdvance("ORD-1", "tailor-1", 28_000_00, "NGN", Now);
        Assert.Equal(("advance:ORD-1", LedgerTransactionKind.TailorAdvance), (posting.IdempotencyKey, posting.Kind));
        Assert.Equal(0, posting.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(posting.Entries, e => e.Account == "escrow:ORD-1" && e.AmountMinor == 28_000_00);
        Assert.Contains(posting.Entries, e => e.Account == "payable:tailor-1" && e.AmountMinor == -28_000_00);
        Assert.Equal((PayoutPurpose.TailorAdvance, "advance:ORD-1"),
            (Payout.ForTailorAdvance("ORD-1", "tailor-1", 28_000_00, "NGN", Now) is var p ? (p.Purpose, p.EarningKey) : default));

        var control = PayoutControl.Default();
        Assert.Equal(7_000, control.TailorAdvanceBps);
        Assert.Throws<ArgumentOutOfRangeException>(() => control.SetTailorAdvance(10_001, "admin", Now));
    }

    [Theory]
    [InlineData(2_070_00, 4_000_00, 0, 50_000_00, 2_070_00)]     // the customer's delivery money covers the rider
    [InlineData(2_070_00, 4_000_00, 2_070_00, 50_000_00, 1_930_00)] // second trip: only what's left of the delivery money
    [InlineData(2_070_00, 0, 0, 50_000_00, 0)]                    // free trips: TailorFit pays the rider
    [InlineData(2_070_00, 4_000_00, 0, 1_000_00, 1_000_00)]       // never more than escrow holds
    public void Rider_pay_comes_from_the_delivery_money_and_TailorFit_covers_the_rest(
        long pay, long deliveryNet, long taken, long available, long expected) =>
        Assert.Equal(expected, EscrowRelease.RiderPayFromEscrow(pay, deliveryNet, taken, available));

    [Fact]
    public void Rider_earnings_balance_with_TailorFit_covering_the_shortfall()
    {
        var posting = LedgerPostings.RiderEarned("LEG-1", "ORD-1", "rider-1", 2_070_00, 1_500_00, "NGN", Now);
        Assert.Equal(0, posting.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(posting.Entries, e => e.Account == "escrow:ORD-1" && e.AmountMinor == 1_500_00);
        Assert.Contains(posting.Entries, e => e.Account == "revenue:platform" && e.AmountMinor == 570_00);
        Assert.Contains(posting.Entries, e => e.Account == "payable:rider-1" && e.AmountMinor == -2_070_00);
        Assert.Equal("rider:LEG-1", posting.IdempotencyKey);
    }

    [Fact]
    public void A_payout_attempt_gets_a_fresh_lowercase_reference_and_a_failure_can_be_retried()
    {
        var payout = Payout.ForTailor("ORD-1", "tailor-1", 40_000_00, "NGN", Now);
        var first = payout.Reference;
        payout.StartSending("BA-1", "RCP_1", Now);
        Assert.NotEqual(first, payout.Reference);
        Assert.Matches("^[a-z0-9-]{16,50}$", payout.Reference);
        Assert.Equal(PayoutStatus.Sending, payout.Status);

        Assert.True(payout.MarkFailed("Bank down", Now));
        Assert.False(payout.MarkFailed("Again", Now));
        Assert.NotNull(payout.Hold("No", Now));
        Assert.Null(payout.Resume(Now));
        payout.StartSending("BA-1", "RCP_1", Now);
        Assert.Equal(2, payout.Attempts);
        Assert.True(payout.MarkPaid("TRF_1", Now));
        Assert.False(payout.MarkFailed("Late", Now));
    }

    [Fact]
    public void Each_payout_attempt_posts_and_reverses_with_its_own_key()
    {
        var payout = Payout.ForRider("LEG-1", "ORD-1", "rider-1", 2_070_00, "NGN", Now);
        payout.StartSending("BA-1", "RCP_1", Now);
        var sent = LedgerPostings.PayoutSent(payout, "paystack", Now);
        var reversed = LedgerPostings.PayoutReversed(payout, "paystack", Now);
        Assert.Equal(0, sent.Entries.Sum(e => e.AmountMinor) + reversed.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(sent.Entries, e => e.Account == "clearing:paystack" && e.AmountMinor == -2_070_00);
        Assert.NotEqual(sent.IdempotencyKey, reversed.IdempotencyKey);
    }

    [Fact]
    public void A_new_bank_account_is_paid_only_after_its_cooling_off_period()
    {
        var account = PayoutAccount.Verified("user-1", "058", "GTBank", "0123456789", "ADA OBI", "RCP_1", "NGN", Now);
        Assert.Equal(Now.AddHours(24), account.PayableFrom(TimeSpan.FromHours(24)));
        Assert.Equal("******6789", account.MaskedAccountNumber);

        account.Replace("044", "Access", "9876543210", "ADA OBI", "RCP_2", "NGN", Now.AddDays(10));
        Assert.Equal(Now.AddDays(10).AddHours(24), account.PayableFrom(TimeSpan.FromHours(24)));
    }

    [Fact]
    public void A_refund_returns_escrow_and_its_tax_and_a_failure_puts_both_back()
    {
        var payment = Payment.Start("ORD-1", "cus-1", "paystack", 107_500, "NGN", Now, 7_500, "vat:NG");
        payment.MarkSucceeded("1", Now);
        var refund = Refund.Create(payment, RefundKind.Admin, "admin:1", 10_000, 750, "Goodwill", "admin-1", Now);
        Assert.Equal(10_750, refund.AmountMinor);
        refund.StartSending(Now);

        var sent = LedgerPostings.RefundSent(refund, "paystack", Now);
        Assert.Contains(sent.Entries, e => e.Account == "tax:vat:ng" && e.AmountMinor == 750);
        Assert.Contains(sent.Entries, e => e.Account == "escrow:ORD-1" && e.AmountMinor == 10_000);
        Assert.True(refund.MarkFailed("Card closed", Now));
        var back = LedgerPostings.RefundReversed(refund, "paystack", Now);
        Assert.Equal(0, sent.Entries.Concat(back.Entries).GroupBy(e => e.Account).Sum(g => Math.Abs(g.Sum(e => e.AmountMinor))));

        Assert.Throws<ArgumentOutOfRangeException>(() => Refund.Create(payment, RefundKind.Admin, "admin:2", 0, 0, "Nothing", null, Now));
    }
}
