using Microsoft.Extensions.Logging;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>
/// T24 settings. <see cref="AutoCompleteAfter"/>: a Delivered order the customer neither confirms nor sends back is
/// completed (and its escrow released) this long after delivery (ESCROW_AUTO_RELEASE_DAYS, default 3).
/// <see cref="NewAccountHold"/>: payouts wait this long after a bank account is added or changed
/// (PAYOUT_NEW_ACCOUNT_HOLD_HOURS, default 24).
/// </summary>
public sealed record PayoutOptions(TimeSpan AutoCompleteAfter, TimeSpan NewAccountHold);

internal static class Naira
{
    /// <summary>Kobo for people: 450000 becomes "₦4,500".</summary>
    public static string Format(long minor) => minor % 100 == 0 ? $"₦{minor / 100:N0}" : $"₦{minor / 100m:N2}";
}

/// <summary>
/// Moves an order's escrow when the order or its trips reach a milestone: the fabric reaching the tailor pays their
/// advance (part of their share), a finished trip books the rider's pay, a completed order releases the rest of the
/// tailor's share, TailorFit's revenue and the unused extras buffer, a cancelled order refunds what is left. Every step is idempotent (unique ledger keys, unique payout and refund keys), so listeners and
/// the sweep can call it again and again.
/// </summary>
public sealed class OrderEscrow(
    IOrderWorkflow orders,
    ICompletedTrips trips,
    IPaymentRepository payments,
    IPayoutRepository payouts,
    ILedgerQueries ledger,
    INotificationPublisher notifications,
    TimeProvider clock,
    ILogger<OrderEscrow> logger)
{
    /// <summary>Books a finished trip's pay to the rider and queues their payout.</summary>
    public async Task BookRiderEarningAsync(CompletedTrip trip, CancellationToken ct = default)
    {
        if (trip.RiderPayMinor <= 0) return;

        var chargesTailor = false;
        var booked = await payouts.WithOrderLockAsync(trip.OrderId, async token =>
        {
            if ((await ledger.ExistingKeysAsync([$"rider:{trip.TripId}"], token)).Count > 0) return null;

            var order = await orders.FindForPaymentAsync(trip.OrderId, token);
            if (order is null) return null;

            var deliveryNet = order.Split is { } s ? s.DeliveryFeeMinor - s.DeliveryTaxMinor : 0;
            var taken = await ledger.EscrowDebitsAsync(order.OrderId, LedgerTransactionKind.RiderEarned, token);
            var available = await AvailableAsync(order.OrderId, token);
            // A remake trip after a wrong body scan is TailorFit's cost, not the tailor's or the customer's.
            chargesTailor = trip.ChargedToTailor && !(order.ScanAtFault && ConfirmScanFault.CoversTrip(trip));
            // A trip the tailor is responsible for (T29) never uses the customer's money: TailorFit pays and the tailor owes it.
            var fromEscrow = trip.ChargedToTailor ? 0 : EscrowRelease.RiderPayFromEscrow(trip.RiderPayMinor, deliveryNet, taken, available);

            var now = clock.GetUtcNow();
            payouts.Add(LedgerPostings.RiderEarned(trip.TripId, order.OrderId, trip.RiderUserId, trip.RiderPayMinor, fromEscrow, trip.Currency, now));
            payouts.Add(Payout.ForRider(trip.TripId, order.OrderId, trip.RiderUserId, trip.RiderPayMinor, trip.Currency, now));
            if (chargesTailor)
                payouts.Add(LedgerPostings.TripChargedToTailor(trip.TripId, order.OrderId, order.TailorUserId, trip.RiderPayMinor, trip.Currency, now));
            return await payouts.TrySaveChangesAsync(token) ? order : null;
        }, ct);

        if (booked is not null)
        {
            if (chargesTailor)
            {
                await notifications.NotifyUserAsync(booked.TailorUserId, "Tailor", "Rider trip charged to you",
                    $"The {Naira.Format(trip.RiderPayMinor)} rider trip on \"{booked.Title}\" is your cost, because it was for a remake or for returning the fabric after a late order. " +
                    "We paid the rider and will take it from your next payout.", ct: ct);
            }
            await notifications.NotifyUserAsync(trip.RiderUserId, "Rider", "Trip pay earned",
                $"You earned {Naira.Format(trip.RiderPayMinor)} for your trip on order {trip.OrderId}. We'll send it to your bank account.", ct: ct);
        }
    }

    /// <summary>
    /// Order states in which the fabric is with the tailor and work has started (or finished): their advance is due.
    /// Not while Disputed: an admin decides first, and resuming the order pays it.
    /// </summary>
    internal static readonly IReadOnlySet<string> AdvanceDueStatuses = new HashSet<string>
    {
        "MaterialReceived", "TimelineIssued", "Cutting", "Sewing", "FittingQC", "ReadyForPickup", "OutForDelivery", "Delivered", "Rework"
    };

    /// <summary>
    /// The fabric is with the tailor: pays them the advance, a set part of their share (PayoutControl.TailorAdvanceBps,
    /// 70% by default). Once per order; the rest is paid when the order completes.
    /// </summary>
    public async Task PayAdvanceAsync(string orderId, CancellationToken ct = default)
    {
        var paid = await payouts.WithOrderLockAsync(orderId, async token =>
        {
            if ((await ledger.ExistingKeysAsync([$"advance:{orderId}", $"release:{orderId}"], token)).Count > 0)
                return ((OrderPaymentInfo Order, long Amount, long Kept)?)null;
            var order = await orders.FindForPaymentAsync(orderId, token);
            if (order is not { Split: { } split } || !AdvanceDueStatuses.Contains(order.Status)) return null;

            var advanceBps = (await payouts.GetControlAsync(token)).TailorAdvanceBps;
            if (advanceBps <= 0) return null;
            if (await SinglePaymentAsync(order, token) is null) return null;

            var amount = EscrowRelease.TailorAdvance(
                split.GarmentMinor - split.GarmentTaxMinor, split.TailorShareBps, advanceBps, await AvailableAsync(orderId, token), split.DeliveryExtrasMinor,
                split.TailorDiscountMinor);
            if (amount <= 0) return null;

            var now = clock.GetUtcNow();
            payouts.Add(LedgerPostings.TailorAdvance(orderId, order.TailorUserId, amount, order.Currency, now));
            var kept = await KeepForDebtAsync(order.TailorUserId, orderId, $"advance:{orderId}", amount, order.Currency, token);
            if (amount > kept) payouts.Add(Payout.ForTailorAdvance(orderId, order.TailorUserId, amount - kept, order.Currency, now));
            return await payouts.TrySaveChangesAsync(token) ? (order, amount, kept) : null;
        }, ct);

        if (paid is { } p)
        {
            var sent = p.Kept == 0
                ? $"{Naira.Format(p.Amount)} of your pay is on its way to your bank account."
                : $"{Naira.Format(p.Amount)} of your pay is released. We kept {Naira.Format(p.Kept)} towards what you owe TailorFit" +
                  (p.Amount > p.Kept ? $" and are sending {Naira.Format(p.Amount - p.Kept)} to your bank account." : ".");
            await notifications.NotifyUserAsync(p.Order.TailorUserId, "Tailor", "Part payment released",
                $"The fabric for \"{p.Order.Title}\" is with you, so {sent} " +
                "The rest follows when the customer has the finished garment.", ct: ct);
        }
    }

    /// <summary>A completed order: pays the rest of the tailor's share, returns the unused extras buffer and books TailorFit's revenue.</summary>
    public async Task ReleaseAsync(string orderId, CancellationToken ct = default)
    {
        await BookFinishedTripsAsync(orderId, ct);

        var released = await payouts.WithOrderLockAsync(orderId, async token =>
        {
            if ((await ledger.ExistingKeysAsync([$"release:{orderId}"], token)).Count > 0)
                return ((OrderPaymentInfo Order, long Tailor, long Advance, long Extras, long Kept)?)null;
            var order = await orders.FindForPaymentAsync(orderId, token);
            if (order is not { Status: "Completed", Split: { } split }) return null;

            var payment = await SinglePaymentAsync(order, token);
            if (payment is null) return null;

            var available = await AvailableAsync(orderId, token);
            var advance = await ledger.EscrowDebitsAsync(orderId, LedgerTransactionKind.TailorAdvance, token);
            var (extras, tailor, revenue) = EscrowRelease.Split(
                available, split.GarmentMinor - split.GarmentTaxMinor, split.TailorShareBps, split.DeliveryExtrasMinor, advance,
                split.TailorDiscountMinor);
            if (extras + tailor + revenue == 0) return null;

            var now = clock.GetUtcNow();
            if (LedgerPostings.EscrowReleased(orderId, order.TailorUserId, tailor, revenue, order.Currency, now) is { } release)
                payouts.Add(release);
            var kept = tailor > 0 ? await KeepForDebtAsync(order.TailorUserId, orderId, $"tailor:{orderId}", tailor, order.Currency, token) : 0;
            if (tailor > kept) payouts.Add(Payout.ForTailor(orderId, order.TailorUserId, tailor - kept, order.Currency, now));
            if (extras > 0)
            {
                payouts.Add(Refund.Create(payment, RefundKind.ExtrasBuffer, $"extras:{orderId}", extras, 0,
                    "Unused delivery extras buffer, returned when the order completed.", null, now));
            }
            return await payouts.TrySaveChangesAsync(token) ? (order, tailor, advance, extras, kept) : null;
        }, ct);

        if (released is not { } r) return;
        if (r.Tailor > 0)
        {
            var what = r.Advance > 0 ? $"The balance of your pay, {Naira.Format(r.Tailor)}," : Naira.Format(r.Tailor);
            var where = r.Kept == 0
                ? "is released to you and on its way to your bank account."
                : $"is released to you. We kept {Naira.Format(r.Kept)} towards what you owe TailorFit" +
                  (r.Tailor > r.Kept ? $" and are sending {Naira.Format(r.Tailor - r.Kept)} to your bank account." : ".");
            await notifications.NotifyUserAsync(r.Order.TailorUserId, "Tailor", "Payment released",
                $"The customer has their \"{r.Order.Title}\". {what} {where}", ct: ct);
        }
        if (r.Extras > 0)
        {
            await notifications.NotifyUserAsync(r.Order.CustomerUserId, "Customer", "Refund on the way",
                $"We're returning the {Naira.Format(r.Extras)} held for delivery extras on \"{r.Order.Title}\"; it wasn't needed.", ct: ct);
        }
    }

    /// <summary>A cancelled order: whatever riders didn't earn goes back to the customer, with the tax inside it.</summary>
    public async Task RefundCancelledAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is not { Status: "Cancelled" }) return;

        await BookFinishedTripsAsync(orderId, ct);

        var (refunded, charged) = await payouts.WithOrderLockAsync(orderId, async token =>
        {
            var lateCharge = 0L;
            if (order.CancelledForLateTailor && (await ledger.ExistingKeysAsync([$"charge:late:{orderId}"], token)).Count == 0)
            {
                // The tailor was late (T29): what the order paid out goes back into escrow so the refund is in full, and the
                // tailor owes it. Riders keep their pay.
                var paidOut = await ledger.EscrowDebitsAsync(orderId, LedgerTransactionKind.TailorAdvance, token)
                    + await ledger.EscrowDebitsAsync(orderId, LedgerTransactionKind.RiderEarned, token);
                if (paidOut > 0)
                {
                    payouts.Add(LedgerPostings.LateTailorCharged(orderId, order.TailorUserId, paidOut, order.Currency, clock.GetUtcNow()));
                    if (!await payouts.TrySaveChangesAsync(token)) return (0L, 0L);
                    lateCharge = paidOut;
                }
            }

            var total = 0L;
            foreach (var payment in (await payments.ListForOrderAsync(orderId, token)).Where(p => p.Status == PaymentStatus.Succeeded))
            {
                var available = await AvailableAsync(orderId, token);
                if (available <= 0) break;
                var refund = await RefundFromEscrowAsync(payment, RefundKind.Cancellation, $"cancel:{payment.Id}", available,
                    "Your order was cancelled.", null, token);
                if (refund is null) continue;
                payouts.Add(refund);
                if (await payouts.TrySaveChangesAsync(token)) total += refund.AmountMinor;
            }
            return (total, lateCharge);
        }, ct);

        if (charged > 0)
        {
            await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Order cancelled: you owe TailorFit",
                $"\"{order.Title}\" was cancelled because it was late, so the customer was refunded in full. " +
                $"The {Naira.Format(charged)} already paid out for it will be taken from your next payouts. Contact support if the delay wasn't your fault.",
                ct: ct);
            await notifications.NotifyRoleAsync("Admin", "Late tailor charged",
                $"Order {orderId} was cancelled for a late tailor. {Naira.Format(charged)} is now owed by tailor {order.TailorUserId} " +
                "and will be taken from their payouts. Hold any of their queued payouts for this order if needed.",
                link: new NotificationLink(orderId), ct: ct);
        }

        if (refunded > 0)
        {
            await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Refund on the way",
                $"\"{order.Title}\" was cancelled, so we're refunding {Naira.Format(refunded)} to the card or account that paid.", ct: ct);
        }
    }

    /// <summary>Queues an automatic full refund when a second payment succeeds for an order that was already paid.</summary>
    public async Task RefundDuplicatePaymentAsync(OrderPaymentInfo order, Payment duplicatePayment, CancellationToken ct = default)
    {
        var refund = await payouts.WithOrderLockAsync(order.OrderId, async token =>
        {
            var available = await AvailableAsync(order.OrderId, token);
            var net = duplicatePayment.AmountMinor - duplicatePayment.TaxMinor;
            var toRefund = Math.Min(available, net);
            if (toRefund <= 0) return null;

            var candidate = await RefundFromEscrowAsync(
                duplicatePayment, RefundKind.Cancellation, $"duplicate:{duplicatePayment.Id}", toRefund,
                "Duplicate payment refunded automatically.", null, token);
            if (candidate is null) return null;
            payouts.Add(candidate);
            return await payouts.TrySaveChangesAsync(token) ? candidate : null;
        }, ct);

        if (refund is not null)
        {
            await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Duplicate payment refunded",
                $"We received an extra payment for \"{order.Title}\", so we're automatically refunding {Naira.Format(refund.AmountMinor)} to the card or account it came from.", ct: ct);
            await notifications.NotifyRoleAsync("Admin", "Duplicate payment auto-refunded",
                $"Order {order.OrderId} received duplicate payment {duplicatePayment.Reference}; queued refund {refund.Id} ({Naira.Format(refund.AmountMinor)}).",
                link: new NotificationLink(order.OrderId), ct: ct);
        }
    }

    /// <summary>
    /// A refund of <paramref name="escrowMinor"/> from escrow plus the matching share of the payment's tax, or null when
    /// this business event already has one.
    /// </summary>
    internal async Task<Refund?> RefundFromEscrowAsync(
        Payment payment, RefundKind kind, string key, long escrowMinor, string reason, string? adminUserId, CancellationToken ct)
    {
        if (await payouts.RefundExistsAsync(key, ct)) return null;
        var net = payment.AmountMinor - payment.TaxMinor - await payouts.RefundedEscrowForPaymentAsync(payment.Id, ct);
        escrowMinor = Math.Min(escrowMinor, net);
        if (escrowMinor <= 0) return null;

        var tax = Math.Clamp(
            EscrowRelease.TaxOnNet(escrowMinor, payment.AmountMinor, payment.TaxMinor), 0, payment.TaxMinor - await payouts.RefundedTaxAsync(payment.Id, ct));
        return Refund.Create(payment, kind, key, escrowMinor, tax, reason, adminUserId, clock.GetUtcNow());
    }

    /// <summary>Escrow not yet reserved by a queued refund.</summary>
    internal async Task<long> AvailableAsync(string orderId, CancellationToken ct) =>
        await ledger.EscrowBalanceAsync(orderId, ct) - await payouts.QueuedRefundEscrowAsync(orderId, ct);

    /// <summary>The first succeeded payment on this order that still has unrefunded escrow.</summary>
    internal async Task<Payment?> RefundablePaymentAsync(string orderId, CancellationToken ct)
    {
        var succeeded = (await payments.ListForOrderAsync(orderId, ct))
            .Where(p => p.Status == PaymentStatus.Succeeded)
            .OrderByDescending(p => p.PaidAtUtc ?? p.CreatedAtUtc)
            .ToList();
        foreach (var payment in succeeded)
        {
            var net = payment.AmountMinor - payment.TaxMinor;
            if (net - await payouts.RefundedEscrowForPaymentAsync(payment.Id, ct) > 0) return payment;
        }
        return null;
    }

    /// <summary>The order's one unrefunded succeeded payment. Multiple unrefunded payments need a person: nothing is released.</summary>
    internal async Task<Payment?> SinglePaymentAsync(OrderPaymentInfo order, CancellationToken ct)
    {
        var succeeded = (await payments.ListForOrderAsync(order.OrderId, ct)).Where(p => p.Status == PaymentStatus.Succeeded).ToList();
        var active = new List<Payment>(succeeded.Count);
        foreach (var payment in succeeded)
        {
            var net = payment.AmountMinor - payment.TaxMinor;
            if (net - await payouts.RefundedEscrowForPaymentAsync(payment.Id, ct) > 0) active.Add(payment);
        }
        if (active.Count == 1) return active[0];
        if (active.Count == 2
            && active[0].WishlistGiftId is { } giftId
            && active[1].WishlistGiftId == giftId
            && active[0].IsFromWishlistGift != active[1].IsFromWishlistGift
            && active[0].AmountMinor + active[1].AmountMinor == order.TotalMinor)
        {
            // Valid wishlist gift + customer delivery balance pair: return the customer's balance payment so unused
            // delivery extras buffer refunds back to the customer who paid for delivery.
            return active.Single(p => !p.IsFromWishlistGift);
        }
        if (active.Count > 1)
        {
            logger.LogWarning("Order {OrderId} has {Count} unrefunded succeeded payments; escrow not released", order.OrderId, active.Count);
            await notifications.NotifyRoleAsync("Admin", "Escrow needs a review",
                $"Order {order.OrderId} was paid {active.Count} times. Its escrow is held until you refund the extra payment.",
                link: new NotificationLink(order.OrderId), ct: ct);
        }
        return null;
    }

    /// <summary>
    /// Inside the order lock: how much of a tailor's earning is kept back for what they owe (T29), posted against the
    /// earning's own key so it happens once. Serialized per tailor so two payouts can't both settle the same debt.
    /// </summary>
    private async Task<long> KeepForDebtAsync(string tailorUserId, string orderId, string earningKey, long amount, string currency, CancellationToken ct)
    {
        await payouts.LockTailorDebtAsync(tailorUserId, ct);
        var owed = await ledger.AccountBalanceAsync(LedgerAccounts.Receivable(tailorUserId), ct);
        var kept = Math.Min(owed, amount);
        if (kept <= 0) return 0;
        payouts.Add(LedgerPostings.DebtRecovered(earningKey, orderId, tailorUserId, kept, currency, clock.GetUtcNow()));
        return kept;
    }

    private async Task BookFinishedTripsAsync(string orderId, CancellationToken ct)
    {
        foreach (var trip in await trips.ListForOrderAsync(orderId, ct)) await BookRiderEarningAsync(trip, ct);
    }
}

/// <summary>
/// The fabric reaching the tailor pays their advance (MaterialReceived, or TimelineIssued for an order with no fabric to
/// collect); completing an order releases its escrow; cancelling it refunds what is left.
/// </summary>
public sealed class OrderMoneyListener(OrderEscrow escrow) : IOrderStatusChangedHandler
{
    public Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default) => change.ToStatus switch
    {
        "MaterialReceived" or "TimelineIssued" => escrow.PayAdvanceAsync(change.OrderId, ct),
        "Completed" => escrow.ReleaseAsync(change.OrderId, ct),
        "Cancelled" => escrow.RefundCancelledAsync(change.OrderId, ct),
        _ => Task.CompletedTask
    };
}

/// <summary>A finished trip books the rider's pay.</summary>
public sealed class TripEarningsListener(OrderEscrow escrow) : ITripCompletedHandler
{
    public Task HandleAsync(CompletedTrip trip, CancellationToken ct = default) => escrow.BookRiderEarningAsync(trip, ct);
}

/// <summary>
/// The escrow timer: a Delivered order the customer hasn't confirmed or sent back is completed automatically after
/// <see cref="PayoutOptions.AutoCompleteAfter"/>, which releases its escrow like a confirmation would.
/// </summary>
public sealed class EscrowTimer(IOrderWorkflow orders, PayoutOptions options, ILogger<EscrowTimer> logger)
{
    private const int BatchSize = 100;

    public async Task RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var days = (int)Math.Round(options.AutoCompleteAfter.TotalDays);
        foreach (var orderId in await orders.ListDeliveredBeforeAsync(now - options.AutoCompleteAfter, BatchSize, ct))
        {
            var moved = await orders.ApplySystemTransitionAsync(
                orderId, "Completed", $"Completed automatically {days} days after delivery, as the customer didn't ask for changes.", ct);
            if (!moved.IsSuccess) logger.LogInformation("Order {OrderId} not auto-completed: {Reason}", orderId, moved.Error!.Message);
        }
    }
}
