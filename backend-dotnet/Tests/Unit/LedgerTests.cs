using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class LedgerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_capture_debits_the_provider_and_credits_the_orders_escrow()
    {
        var payment = Payment.Start("ORD-1", "cus", "paystack", 50_000_00, "NGN", Now);
        payment.MarkSucceeded("123", Now);

        var capture = LedgerTransaction.Capture(payment, Now);

        Assert.Equal($"capture:{payment.Id}", capture.IdempotencyKey);
        Assert.Equal(0, capture.Entries.Sum(e => e.AmountMinor));
        Assert.Equal(50_000_00, capture.Entries.Single(e => e.Account == "clearing:paystack").AmountMinor);
        Assert.Equal(-50_000_00, capture.Entries.Single(e => e.Account == "escrow:ORD-1").AmountMinor);
    }

    [Fact]
    public void Unbalanced_or_empty_transactions_are_refused()
    {
        Assert.Throws<InvalidOperationException>(() =>
            LedgerTransaction.Post(LedgerTransactionKind.PaymentCaptured, "k1", null, null, "NGN", "x", [("a", 100), ("b", -99)], Now));
        Assert.Throws<InvalidOperationException>(() =>
            LedgerTransaction.Post(LedgerTransactionKind.PaymentCaptured, "k2", null, null, "NGN", "x", [("a", 0), ("b", 0)], Now));
        Assert.Throws<InvalidOperationException>(() =>
            LedgerTransaction.Post(LedgerTransactionKind.PaymentCaptured, "k3", null, null, "NGN", "x", [("a", 100)], Now));
    }

    [Fact]
    public void A_payment_settles_once_and_a_failure_never_overrides_success()
    {
        var payment = Payment.Start("ORD-1", "cus", "paystack", 100, "NGN", Now);
        payment.MarkSucceeded("1", Now);

        Assert.Throws<InvalidOperationException>(() => payment.MarkSucceeded("2", Now));
        payment.MarkFailed("late failure");
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);
        Assert.StartsWith("TF-", payment.Reference);
        Assert.Throws<ArgumentOutOfRangeException>(() => Payment.Start("ORD-1", "cus", "paystack", 0, "NGN", Now));
    }
}
