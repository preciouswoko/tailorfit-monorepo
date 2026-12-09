using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>
/// Checks that the ledger, the payments and the orders agree. Each problem is one mismatch:
/// <list type="bullet">
/// <item>UnbalancedTransaction: a ledger transaction whose entries don't sum to zero.</item>
/// <item>MissingCapture: a succeeded payment with no capture in the ledger.</item>
/// <item>CaptureAmount: a capture that doesn't equal its payment's gross amount.</item>
/// <item>TaxAmount: a capture whose tax credit doesn't equal the payment's tax.</item>
/// <item>CaptureWithoutPayment: a capture whose payment isn't Succeeded.</item>
/// <item>EscrowAmount: a paid order whose captured escrow isn't exactly its checkout total less tax.</item>
/// <item>UnpaidOrderHoldsMoney: escrow on an order that was never marked Paid.</item>
/// <item>RefundDue: escrow on a cancelled order that no queued refund will return.</item>
/// <item>ReleaseDue: escrow on a completed order that no queued refund will return.</item>
/// <item>PayableMismatch: what the ledger says we owe a tailor or rider differs from their unsent payouts.</item>
/// </list>
/// </summary>
public sealed class ReconcilePayments(ILedgerQueries ledger, IOrderWorkflow orders, TimeProvider clock)
{
    public async Task<ReconciliationReport> HandleAsync(CancellationToken ct = default)
    {
        var data = await ledger.LoadForReconciliationAsync(ct);
        var mismatches = new List<ReconciliationMismatch>();

        foreach (var t in data.Transactions.Where(t => t.Sum != 0))
            mismatches.Add(new("UnbalancedTransaction", null, t.PaymentId, $"Transaction {t.TransactionId} sums to {t.Sum}."));

        var captures = data.Transactions.Where(t => t.Kind == nameof(LedgerTransactionKind.PaymentCaptured) && t.PaymentId is not null)
            .ToLookup(t => t.PaymentId!);
        var paymentsById = data.Payments.ToDictionary(p => p.Id);

        foreach (var payment in data.Payments.Where(p => p.Status == PaymentStatus.Succeeded))
        {
            var captured = captures[payment.Id].ToList();
            if (captured.Count == 0)
                mismatches.Add(new("MissingCapture", payment.OrderId, payment.Id, "Succeeded payment has no ledger capture."));
            else if (captured.Sum(c => c.Debits) != payment.AmountMinor)
                mismatches.Add(new("CaptureAmount", payment.OrderId, payment.Id,
                    $"Captured {captured.Sum(c => c.Debits)}, payment is {payment.AmountMinor}."));
            else if (captured.Sum(c => c.TaxCredits) != payment.TaxMinor)
                mismatches.Add(new("TaxAmount", payment.OrderId, payment.Id,
                    $"Tax recorded {captured.Sum(c => c.TaxCredits)}, payment's tax is {payment.TaxMinor}."));
        }

        foreach (var capture in captures.SelectMany(g => g))
        {
            if (!paymentsById.TryGetValue(capture.PaymentId!, out var p) || p.Status != PaymentStatus.Succeeded)
                mismatches.Add(new("CaptureWithoutPayment", p?.OrderId, capture.PaymentId, $"Transaction {capture.TransactionId} has no succeeded payment."));
        }

        var balances = data.EscrowBalances.ToDictionary(b => b.OrderId, b => b.Balance);
        var capturedByOrder = data.EscrowCaptured.ToDictionary(c => c.OrderId, c => c.Captured);
        var queuedByOrder = data.QueuedRefunds.ToDictionary(q => q.OrderId, q => q.EscrowMinor);
        var orderIds = balances.Keys.Union(data.Payments.Where(p => p.Status == PaymentStatus.Succeeded).Select(p => p.OrderId)).ToList();
        var infos = (await orders.FindManyForPaymentAsync(orderIds, ct)).ToDictionary(o => o.OrderId);

        foreach (var orderId in orderIds)
        {
            var balance = balances.GetValueOrDefault(orderId);
            var unreserved = balance - queuedByOrder.GetValueOrDefault(orderId);
            var captured = capturedByOrder.GetValueOrDefault(orderId);
            if (!infos.TryGetValue(orderId, out var order))
            {
                mismatches.Add(new("EscrowAmount", orderId, null, $"Escrow holds {balance} for an order that doesn't exist."));
                continue;
            }

            if (order.Status == "Cancelled")
            {
                if (unreserved != 0) mismatches.Add(new("RefundDue", orderId, null, $"Cancelled order still holds {unreserved} in escrow."));
                continue;
            }
            if (!order.IsFunded && order.Status != "Completed")
            {
                if (balance != 0) mismatches.Add(new("UnpaidOrderHoldsMoney", orderId, null, $"Order is {order.Status} but escrow holds {balance}."));
                continue;
            }

            // Tax goes to the tax account, not escrow. Riders, releases and refunds take escrow out later.
            var expected = order.TotalMinor - order.TaxMinor;
            if (captured != expected)
                mismatches.Add(new("EscrowAmount", orderId, null, $"Escrow captured {captured}, expected {expected} (total {order.TotalMinor} less tax {order.TaxMinor})."));
            else if (order.Status == "Completed" && unreserved != 0)
                mismatches.Add(new("ReleaseDue", orderId, null, $"Completed order still holds {unreserved} in escrow."));
        }

        var owed = data.PayoutsOutstanding.ToDictionary(o => o.UserId, o => o.Owed);
        foreach (var userId in data.PayableBalances.Select(p => p.UserId).Union(owed.Keys))
        {
            var balance = data.PayableBalances.FirstOrDefault(p => p.UserId == userId).Balance;
            if (balance != owed.GetValueOrDefault(userId))
                mismatches.Add(new("PayableMismatch", null, null, $"Ledger owes user {userId} {balance}; unsent payouts total {owed.GetValueOrDefault(userId)}."));
        }

        return new ReconciliationReport(
            clock.GetUtcNow(), data.Payments.Count, data.Transactions.Count, data.EscrowBalances.Sum(b => b.Balance), mismatches);
    }
}
