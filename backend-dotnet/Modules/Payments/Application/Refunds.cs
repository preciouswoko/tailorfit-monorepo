using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>
/// An admin returns money to the customer of a disputed or cancelled order: an amount they choose (what the customer
/// gets back, tax included) or, with no amount, everything still held. It can't exceed what escrow holds, so money a
/// rider earned or the tailor was released never comes back out. Audit-logged; the customer is told.
/// </summary>
public sealed class RequestRefund(
    IOrderWorkflow orders,
    OrderEscrow escrow,
    IPayoutRepository payouts,
    IAuditLog audit,
    INotificationPublisher notifications)
{
    private static readonly string[] Refundable = ["Disputed", "Cancelled"];

    public async Task<Result<RefundResponse>> HandleAsync(string adminUserId, string orderId, CreateRefundRequest request, CancellationToken ct = default)
    {
        var (reason, invalid) = PayoutMapper.Reason(request.Reason, Refund.MaxReasonLength);
        if (invalid is not null) return invalid;
        if (request.AmountMinor is <= 0) return Error.Validation("amountMinor must be more than zero, or left out to refund everything held.");

        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        if (!Refundable.Contains(order.Status))
            return Error.Conflict($"Only a disputed or cancelled order can be refunded; this one is {order.Status}. Dispute it first.");

        var created = await payouts.WithOrderLockAsync<Result<Refund>>(orderId, async token =>
        {
            var payment = await escrow.RefundablePaymentAsync(orderId, token);
            if (payment is null) return Error.Conflict("This order has no captured payment left to refund.");

            var available = await escrow.AvailableAsync(orderId, token);
            if (available <= 0) return Error.Conflict("Nothing is left in escrow for this order.");

            var escrowPart = available;
            if (request.AmountMinor is { } gross)
            {
                escrowPart = gross - EscrowRelease.TaxInside(gross, payment.AmountMinor, payment.TaxMinor);
                if (escrowPart > available)
                {
                    var most = available + EscrowRelease.TaxOnNet(available, payment.AmountMinor, payment.TaxMinor);
                    return Error.Conflict($"At most {most} can be refunded: that is what escrow still holds, with its tax.");
                }
            }

            var refund = await escrow.RefundFromEscrowAsync(payment, RefundKind.Admin, $"admin:{Guid.NewGuid():N}", escrowPart, reason!, adminUserId, token);
            if (refund is null) return Error.Conflict("Nothing is left to refund.");
            payouts.Add(refund);
            if (!await payouts.TrySaveChangesAsync(token)) return Error.Conflict("The order's money changed meanwhile. Reload and try again.");
            return refund;
        }, ct);
        if (!created.IsSuccess) return created.Error!;
        var refund = created.Value!;

        await audit.RecordAsync(adminUserId, AuditActions.RefundIssued, AuditSubjectTypes.Refund, refund.Id,
            $"Order {orderId}: {refund.AmountMinor} {refund.Currency}. {reason}", ct);
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Refund on the way",
            $"We're refunding {Naira.Format(refund.AmountMinor)} for \"{order.Title}\" to the card or account you paid with.", ct: ct);
        return PayoutMapper.ToResponse(refund);
    }
}

/// <summary>An admin sends a failed (or unreachable Sending) refund again, once the cause is fixed. Audit-logged.</summary>
public sealed class RetryRefund(IPayoutRepository payouts, IPaymentProvider provider, OrderEscrow escrow, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<RefundResponse>> HandleAsync(string adminUserId, string refundId, PayoutActionRequest request, CancellationToken ct = default)
    {
        var (reason, invalid) = PayoutMapper.Reason(request.Reason, Refund.MaxReasonLength);
        if (invalid is not null) return invalid;

        var existing = await payouts.FindRefundAsync(refundId, ct);
        if (existing is null) return Error.NotFound();

        var retried = await payouts.WithOrderLockAsync<Result<Refund>>(existing.OrderId, async token =>
        {
            var refund = await payouts.FindRefundAsync(refundId, token);
            if (refund is null) return Error.NotFound();
            var now = clock.GetUtcNow();

            // A refund whose initial provider call was unreachable has no ProviderRefundId and already debited escrow.
            // Reverse that attempt's ledger posting before re-queueing so escrow stays balanced and admin can retry.
            if (refund.Status == RefundStatus.Sending && refund.ProviderRefundId is null)
            {
                if (!refund.MarkFailed("Provider outcome was unknown; reversed by admin for retry.", now))
                    return Error.Conflict("The refund changed meanwhile. Reload and try again.");
                payouts.Add(LedgerPostings.RefundReversed(refund, provider.Name, now));
            }
            else if (await escrow.AvailableAsync(refund.OrderId, token) < refund.EscrowMinor)
            {
                return Error.Conflict("Escrow no longer holds enough for this refund.");
            }

            var refusal = refund.Retry(now);
            if (refusal is not null) return Error.Conflict(refusal);
            if (!await payouts.TrySaveChangesAsync(token)) return Error.Conflict("The refund changed meanwhile. Reload and try again.");
            return refund;
        }, ct);
        if (!retried.IsSuccess) return retried.Error!;

        var refund = retried.Value!;
        await audit.RecordAsync(adminUserId, AuditActions.RefundRetried, AuditSubjectTypes.Refund, refund.Id, reason, ct);
        return PayoutMapper.ToResponse(refund);
    }
}
