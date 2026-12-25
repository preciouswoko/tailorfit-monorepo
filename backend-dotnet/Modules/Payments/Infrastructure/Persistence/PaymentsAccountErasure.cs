using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b). Money still moving blocks deletion: an unpaid fabric invoice, a payout or refund not yet
/// in the bank, or a Premium plan that still renews. Payments, refunds, payouts, invoices, subscriptions and the ledger
/// are financial records TailorFit must keep, and stay, but lose the name and email of any guest who paid for the user. Payout bank accounts are kept for 2 years after deletion,
/// then reduced to the bank and last four digits.
/// </summary>
internal sealed class PaymentsAccountErasure(TailorFitDbContext db) : IAccountErasure
{
    private static readonly PayoutStatus[] UnfinishedPayouts =
        [PayoutStatus.Queued, PayoutStatus.Held, PayoutStatus.Sending, PayoutStatus.Sent, PayoutStatus.Failed];

    private static readonly RefundStatus[] UnfinishedRefunds = [RefundStatus.Queued, RefundStatus.Sending, RefundStatus.Pending];

    public async Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default)
    {
        var blockers = new List<AccountDeletionBlocker>();

        if (await db.Set<FabricDamageInvoice>().AsNoTracking()
                .AnyAsync(i => i.UserId == userId && i.Status == FabricInvoiceStatus.Unpaid, ct))
            blockers.Add(new(AccountDeletionBlockerCodes.UnpaidInvoices,
                "You have an unpaid fabric damage invoice. Pay it or contact support first."));

        var debtAccount = LedgerAccounts.Receivable(userId);
        if (await db.Set<LedgerEntry>().AsNoTracking().Where(e => e.Account == debtAccount).SumAsync(e => e.AmountMinor, ct) > 0)
            blockers.Add(new(AccountDeletionBlockerCodes.UnpaidInvoices,
                "You owe TailorFit money for a late order or a rider trip. Pay it or contact support first."));

        var payoutsMoving = await db.Set<Payout>().AsNoTracking()
            .AnyAsync(p => p.UserId == userId && UnfinishedPayouts.Contains(p.Status), ct);
        var refundsMoving = await (
                from r in db.Set<Refund>().AsNoTracking()
                join p in db.Set<Payment>().AsNoTracking() on r.PaymentId equals p.Id
                where p.CustomerUserId == userId && UnfinishedRefunds.Contains(r.Status)
                select r.Id)
            .AnyAsync(ct);
        var giftRefundsMoving = await (
                from r in db.Set<Refund>().AsNoTracking()
                join g in db.Set<WishlistGift>().AsNoTracking() on r.PaymentId equals g.Id
                where g.CustomerUserId == userId && r.Kind == RefundKind.WishlistGift && UnfinishedRefunds.Contains(r.Status)
                select r.Id)
            .AnyAsync(ct);
        if (payoutsMoving || refundsMoving || giftRefundsMoving)
            blockers.Add(new(AccountDeletionBlockerCodes.PayoutsInProgress,
                "Money is still on its way to your bank account. Wait until it arrives, or contact support."));

        if (await db.Set<PremiumSubscription>().AsNoTracking()
                .AnyAsync(s => s.UserId == userId && (s.ProviderStatus == "active" || s.ProviderStatus == "attention"), ct))
            blockers.Add(new(AccountDeletionBlockerCodes.PremiumRenewing,
                "Your Premium plan still renews. Cancel it in Profile > Premium first."));

        return blockers;
    }

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var fromGuests = await db.Set<Payment>().Where(p => p.CustomerUserId == userId && p.PayerEmail != null).ToListAsync(ct);
        foreach (var payment in fromGuests) payment.EraseGuest();
        var gifts = await db.Set<WishlistGift>().Where(g => g.CustomerUserId == userId).ToListAsync(ct);
        foreach (var gift in gifts) gift.EraseGuest();
        await db.SaveChangesAsync(ct);
    }

    public async Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var accounts = await db.Set<PayoutAccount>().Where(a => a.UserId == userId).ToListAsync(ct);
        foreach (var account in accounts) account.RedactForRetention();
        await db.SaveChangesAsync(ct);
    }
}
