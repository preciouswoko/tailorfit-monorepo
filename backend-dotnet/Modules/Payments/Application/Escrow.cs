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
        if ((await ledger.ExistingKeysAsync([$"rider:{trip.TripId}"], ct)).Count > 0) return;

        var order = await orders.FindForPaymentAsync(trip.OrderId, ct);
        if (order is null) return;

        var deliveryNet = order.Split is { } s ? s.DeliveryFeeMinor - s.DeliveryTaxMinor : 0;
        var taken = await ledger.EscrowDebitsAsync(order.OrderId, LedgerTransactionKind.RiderEarned, ct);
        var available = await AvailableAsync(order.OrderId, ct);
        var fromEscrow = EscrowRelease.RiderPayFromEscrow(trip.RiderPayMinor, deliveryNet, taken, available);

        var now = clock.GetUtcNow();
        payouts.Add(LedgerPostings.RiderEarned(trip.TripId, order.OrderId, trip.RiderUserId, trip.RiderPayMinor, fromEscrow, trip.Currency, now));
        payouts.Add(Payout.ForRider(trip.TripId, order.OrderId, trip.RiderUserId, trip.RiderPayMinor, trip.Currency, now));
        if (!await payouts.TrySaveChangesAsync(ct)) return;

        await notifications.NotifyUserAsync(trip.RiderUserId, "Rider", "Trip pay earned",
            $"You earned {Naira.Format(trip.RiderPayMinor)} for your trip on order {order.OrderId}. We'll send it to your bank account.", ct: ct);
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
        if ((await ledger.ExistingKeysAsync([$"advance:{orderId}", $"release:{orderId}"], ct)).Count > 0) return;
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is not { Split: { } split } || !AdvanceDueStatuses.Contains(order.Status)) return;

        var advanceBps = (await payouts.GetControlAsync(ct)).TailorAdvanceBps;
        if (advanceBps <= 0) return;
        if (await SinglePaymentAsync(order, ct) is null) return;

        var amount = EscrowRelease.TailorAdvance(
            split.GarmentMinor - split.GarmentTaxMinor, split.TailorShareBps, advanceBps, await AvailableAsync(orderId, ct), split.DeliveryExtrasMinor);
        if (amount <= 0) return;

        var now = clock.GetUtcNow();
        payouts.Add(LedgerPostings.TailorAdvance(orderId, order.TailorUserId, amount, order.Currency, now));
        payouts.Add(Payout.ForTailorAdvance(orderId, order.TailorUserId, amount, order.Currency, now));
        if (!await payouts.TrySaveChangesAsync(ct)) return;

        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Part payment released",
            $"The fabric for \"{order.Title}\" is with you, so {Naira.Format(amount)} of your pay is on its way to your bank account. " +
            "The rest follows when the customer has the finished garment.", ct: ct);
    }

    /// <summary>A completed order: pays the rest of the tailor's share, returns the unused extras buffer and books TailorFit's revenue.</summary>
    public async Task ReleaseAsync(string orderId, CancellationToken ct = default)
    {
        if ((await ledger.ExistingKeysAsync([$"release:{orderId}"], ct)).Count > 0) return;
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is not { Status: "Completed", Split: { } split }) return;

        await BookFinishedTripsAsync(orderId, ct);

        var payment = await SinglePaymentAsync(order, ct);
        if (payment is null) return;

        var available = await AvailableAsync(orderId, ct);
        var advance = await ledger.EscrowDebitsAsync(orderId, LedgerTransactionKind.TailorAdvance, ct);
        var (extras, tailor, revenue) = EscrowRelease.Split(
            available, split.GarmentMinor - split.GarmentTaxMinor, split.TailorShareBps, split.DeliveryExtrasMinor, advance);
        if (extras + tailor + revenue == 0) return;

        var now = clock.GetUtcNow();
        if (LedgerPostings.EscrowReleased(orderId, order.TailorUserId, tailor, revenue, order.Currency, now) is { } release)
            payouts.Add(release);
        if (tailor > 0) payouts.Add(Payout.ForTailor(orderId, order.TailorUserId, tailor, order.Currency, now));
        if (extras > 0)
        {
            payouts.Add(Refund.Create(payment, RefundKind.ExtrasBuffer, $"extras:{orderId}", extras, 0,
                "Unused delivery extras buffer, returned when the order completed.", null, now));
        }
        if (!await payouts.TrySaveChangesAsync(ct)) return;

        if (tailor > 0)
        {
            var what = advance > 0 ? $"The balance of your pay, {Naira.Format(tailor)}," : Naira.Format(tailor);
            await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Payment released",
                $"The customer has their \"{order.Title}\". {what} is released to you and on its way to your bank account.", ct: ct);
        }
        if (extras > 0)
        {
            await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Refund on the way",
                $"We're returning the {Naira.Format(extras)} held for delivery extras on \"{order.Title}\"; it wasn't needed.", ct: ct);
        }
    }

    /// <summary>A cancelled order: whatever riders didn't earn goes back to the customer, with the tax inside it.</summary>
    public async Task RefundCancelledAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is not { Status: "Cancelled" }) return;

        await BookFinishedTripsAsync(orderId, ct);

        var refunded = 0L;
        foreach (var payment in (await payments.ListForOrderAsync(orderId, ct)).Where(p => p.Status == PaymentStatus.Succeeded))
        {
            var available = await AvailableAsync(orderId, ct);
            if (available <= 0) break;
            var refund = await RefundFromEscrowAsync(payment, RefundKind.Cancellation, $"cancel:{payment.Id}", available,
                "Your order was cancelled.", null, ct);
            if (refund is null) continue;
            payouts.Add(refund);
            if (await payouts.TrySaveChangesAsync(ct)) refunded += refund.AmountMinor;
        }

        if (refunded > 0)
        {
            await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Refund on the way",
                $"\"{order.Title}\" was cancelled, so we're refunding {Naira.Format(refunded)} to the card or account you paid with.", ct: ct);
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
        var net = payment.AmountMinor - payment.TaxMinor;
        escrowMinor = Math.Min(escrowMinor, net);
        if (escrowMinor <= 0) return null;

        var tax = Math.Clamp(
            EscrowRelease.TaxOnNet(escrowMinor, payment.AmountMinor, payment.TaxMinor), 0, payment.TaxMinor - await payouts.RefundedTaxAsync(payment.Id, ct));
        return Refund.Create(payment, kind, key, escrowMinor, tax, reason, adminUserId, clock.GetUtcNow());
    }

    /// <summary>Escrow not yet reserved by a queued refund.</summary>
    internal async Task<long> AvailableAsync(string orderId, CancellationToken ct) =>
        await ledger.EscrowBalanceAsync(orderId, ct) - await payouts.QueuedRefundEscrowAsync(orderId, ct);

    /// <summary>The order's one succeeded payment. Two succeeded payments for one order need a person: nothing is released.</summary>
    internal async Task<Payment?> SinglePaymentAsync(OrderPaymentInfo order, CancellationToken ct)
    {
        var succeeded = (await payments.ListForOrderAsync(order.OrderId, ct)).Where(p => p.Status == PaymentStatus.Succeeded).ToList();
        if (succeeded.Count == 1) return succeeded[0];
        if (succeeded.Count > 1)
        {
            logger.LogWarning("Order {OrderId} has {Count} succeeded payments; escrow not released", order.OrderId, succeeded.Count);
            await notifications.NotifyRoleAsync("Admin", "Escrow needs a review",
                $"Order {order.OrderId} was paid {succeeded.Count} times. Its escrow is held until you refund the extra payment.", ct: ct);
        }
        return null;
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
