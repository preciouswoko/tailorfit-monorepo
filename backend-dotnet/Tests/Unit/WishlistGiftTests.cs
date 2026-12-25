using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class WishlistGiftTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WishlistGift_lifecycle_ledger_postings_and_ndpa_erasure_balance_to_zero()
    {
        var (payer, problem) = GuestPayer.Create("Tunde Adeyemi", "tunde@example.com");
        Assert.Null(problem);
        var gift = WishlistGift.Start("USR-CUST1", "DSN-1", "Indigo Adire Dress", "paystack", 48_000_00, "NGN", payer!, Now);
        Assert.StartsWith("GFT-", gift.Id);
        Assert.StartsWith("TFG-", gift.Reference);
        Assert.Equal(WishlistGiftStatus.Pending, gift.Status);

        gift.MarkFunded("PSTK-123", Now);
        Assert.Equal(WishlistGiftStatus.Funded, gift.Status);
        Assert.Equal(Now.AddDays(30), gift.ExpiresAtUtc);

        var fundedTx = WishlistGiftPostings.Funded(gift, Now);
        Assert.Equal(0, fundedTx.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(fundedTx.Entries, e => e.Account == LedgerAccounts.ProviderClearing("paystack") && e.AmountMinor == 48_000_00);
        Assert.Contains(fundedTx.Entries, e => e.Account == LedgerAccounts.Gift(gift.Id) && e.AmountMinor == -48_000_00);

        var payment = Payment.FromWishlistGift(gift, "ORD-1", 48_000_00, 3_348_84, "VAT:NG", Now);
        Assert.True(payment.IsFromWishlistGift);
        Assert.Equal(gift.Id, payment.WishlistGiftId);
        Assert.Equal(PaymentStatus.Succeeded, payment.Status);

        var captureTx = LedgerTransaction.CaptureFromGift(payment, gift.Id, Now);
        Assert.Equal(LedgerTransactionKind.PaymentCaptured, captureTx.Kind);
        Assert.Equal(0, captureTx.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(captureTx.Entries, e => e.Account == LedgerAccounts.Gift(gift.Id) && e.AmountMinor == 48_000_00);
        Assert.Contains(captureTx.Entries, e => e.Account == LedgerAccounts.Escrow("ORD-1") && e.AmountMinor == -(48_000_00 - 3_348_84));
        Assert.Contains(captureTx.Entries, e => e.Account == LedgerAccounts.TaxPayable("VAT:NG") && e.AmountMinor == -3_348_84);

        gift.MarkApplied("ORD-1", Now);
        Assert.Equal(WishlistGiftStatus.Applied, gift.Status);
        Assert.Equal("ORD-1", gift.OrderId);

        gift.EraseGuest();
        Assert.Equal(Payment.RemovedPayer, gift.PayerName);
        Assert.Equal(Payment.RemovedPayer, gift.PayerEmail);
    }

    [Fact]
    public void Refund_for_wishlist_gift_debits_gift_account_and_reverses_cleanly()
    {
        var (payer, _) = GuestPayer.Create("Ada Obi", "ada@example.com");
        var gift = WishlistGift.Start("USR-CUST1", "DSN-1", "Senator Set", "paystack", 35_000_00, "NGN", payer!, Now);
        gift.MarkFunded("PSTK-456", Now);

        var refund = Refund.ForWishlistGift(gift, $"gift-return:{gift.Id}", 35_000_00, "Returned by customer", Now);
        Assert.Equal(RefundKind.WishlistGift, refund.Kind);
        Assert.Equal(gift.Id, refund.OrderId);
        Assert.Equal(gift.Reference, refund.PaymentReference);

        refund.StartSending(Now);
        var sentTx = LedgerPostings.RefundSent(refund, "paystack", Now);
        Assert.Null(sentTx.OrderId);
        Assert.Equal(0, sentTx.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(sentTx.Entries, e => e.Account == LedgerAccounts.Gift(gift.Id) && e.AmountMinor == 35_000_00);
        Assert.Contains(sentTx.Entries, e => e.Account == LedgerAccounts.ProviderClearing("paystack") && e.AmountMinor == -35_000_00);

        refund.MarkFailed("Provider error", Now);
        var revTx = LedgerPostings.RefundReversed(refund, "paystack", Now);
        Assert.Null(revTx.OrderId);
        Assert.Equal(0, revTx.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(revTx.Entries, e => e.Account == LedgerAccounts.Gift(gift.Id) && e.AmountMinor == -35_000_00);
    }
}
