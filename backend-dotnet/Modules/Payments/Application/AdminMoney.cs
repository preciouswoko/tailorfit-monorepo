using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>The refund queue for operations: every refund, newest first, optionally for one order or in one state.</summary>
public sealed class ListRefunds(IPayoutRepository payouts)
{
    public async Task<Result<PagedResponse<RefundResponse>>> HandleAsync(
        string? orderId, string? status, PageRequest page, CancellationToken ct = default)
    {
        if (!PayoutMapper.TryParse<RefundStatus>(status, out var filter))
            return Error.Validation($"status must be one of {string.Join(", ", Enum.GetNames<RefundStatus>())}.");
        var (items, total) = await payouts.SearchRefundsAsync(string.IsNullOrWhiteSpace(orderId) ? null : orderId.Trim(), filter, page, ct);
        return new PagedResponse<RefundResponse>(items.Select(PayoutMapper.ToResponse).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Escrow held, payouts still owed and recent refunds, for the admin money screen.</summary>
public sealed class GetMoneySummary(ILedgerQueries ledger, IPayoutRepository payouts, TimeProvider clock)
{
    public const string Currency = "NGN";
    public static readonly TimeSpan RecentRefundWindow = TimeSpan.FromDays(30);

    private static readonly PayoutStatus[] Unpaid =
        [PayoutStatus.Queued, PayoutStatus.Held, PayoutStatus.Sending, PayoutStatus.Sent, PayoutStatus.Failed];

    public async Task<MoneySummaryResponse> HandleAsync(CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var (escrowHeld, ordersHolding) = await ledger.EscrowTotalsAsync(ct);
        var payoutRows = await payouts.PayoutTotalsAsync(ct);
        var refunds = await payouts.RefundTotalsAsync(now - RecentRefundWindow, ct);
        var control = await payouts.GetControlAsync(ct);

        PayoutTotals Pending(PayeeRole role)
        {
            var rows = payoutRows.Where(r => r.Role == role && Unpaid.Contains(r.Status)).ToList();
            return new PayoutTotals(rows.Sum(r => r.AmountMinor), rows.Sum(r => r.Count));
        }

        int CountIn(PayoutStatus status) => payoutRows.Where(r => r.Status == status).Sum(r => r.Count);

        return new MoneySummaryResponse(
            Currency, escrowHeld, ordersHolding, Pending(PayeeRole.Tailor), Pending(PayeeRole.Rider), CountIn(PayoutStatus.Held),
            CountIn(PayoutStatus.Failed), refunds.RecentMinor, refunds.RecentCount, refunds.InFlight, refunds.Failed, control.IsFrozen, now);
    }
}

/// <summary>Payouts grouped by payee kind and state.</summary>
public sealed record PayoutTotalRow(PayeeRole Role, PayoutStatus Status, long AmountMinor, int Count);

/// <summary>Refunds created since a moment (failed ones left out), and how many are still on their way or failed.</summary>
public sealed record RefundTotals(long RecentMinor, int RecentCount, int InFlight, int Failed);
