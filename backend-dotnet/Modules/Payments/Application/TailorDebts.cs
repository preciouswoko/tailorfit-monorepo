using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>What a tailor owes TailorFit (T29), read from the ledger: the tailor sees their own, admins anyone's.</summary>
public sealed class GetTailorDebt(ILedgerQueries ledger)
{
    public const int MaxEntries = 50;

    public async Task<TailorDebtResponse> HandleAsync(string tailorUserId, CancellationToken ct = default)
    {
        var account = LedgerAccounts.Receivable(tailorUserId);
        var owed = await ledger.AccountBalanceAsync(account, ct);
        var entries = await ledger.EntriesForAccountAsync(account, MaxEntries, ct);
        return new TailorDebtResponse(
            tailorUserId, owed, entries.FirstOrDefault().Transaction?.Currency ?? "NGN",
            entries.Select(e => new TailorDebtEntryResponse(
                e.Transaction.Kind.ToString(), e.Transaction.OrderId, e.Entry.AmountMinor, e.Transaction.Description, e.Transaction.CreatedAtUtc)).ToList());
    }
}

/// <summary>
/// An admin writes off part or all of what a tailor owes (T29), for example when a late order wasn't the tailor's fault.
/// TailorFit bears it. A reason is required, the tailor is told, and the write-off is audit-logged.
/// </summary>
public sealed class WaiveTailorDebt(
    IPayoutRepository payouts, ILedgerQueries ledger, GetTailorDebt debts, IAuditLog audit, INotificationPublisher notifications, TimeProvider clock)
{
    public const int MaxReasonLength = 300;

    public async Task<Result<TailorDebtResponse>> HandleAsync(
        string adminUserId, string tailorUserId, WaiveTailorDebtRequest request, CancellationToken ct = default)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > MaxReasonLength) return Error.Validation($"reason is required and at most {MaxReasonLength} characters.");
        if (request.AmountMinor is <= 0) return Error.Validation("amountMinor must be more than zero, or left out to write off everything owed.");

        var outcome = await payouts.WithOrderLockAsync($"debt-waiver:{tailorUserId}", async token =>
        {
            await payouts.LockTailorDebtAsync(tailorUserId, token);
            var owed = await ledger.AccountBalanceAsync(LedgerAccounts.Receivable(tailorUserId), token);
            if (owed <= 0) return ((Error?)Error.Conflict("This tailor owes nothing."), 0L);
            var amount = request.AmountMinor ?? owed;
            if (amount > owed) return (Error.Validation($"amountMinor can't be more than what is owed ({owed})."), 0L);

            payouts.Add(LedgerPostings.DebtWaived(Guid.NewGuid().ToString("N"), tailorUserId, amount, "NGN", reason, clock.GetUtcNow()));
            return await payouts.TrySaveChangesAsync(token) ? (null, amount) : (Error.Conflict("Something changed at the same time. Try again."), 0L);
        }, ct);
        if (outcome.Item1 is { } error) return error;

        var waived = outcome.Item2;
        var debt = await debts.HandleAsync(tailorUserId, ct);
        await audit.RecordAsync(adminUserId, AuditActions.TailorDebtWaived, AuditSubjectTypes.TailorDebt, tailorUserId,
            $"Wrote off {Naira.Format(waived)}; {Naira.Format(debt.OwedMinor)} still owed. Reason: {reason}", ct);
        await notifications.NotifyUserAsync(tailorUserId, "Tailor", "Amount owed reduced",
            $"TailorFit wrote off {Naira.Format(waived)} of what you owed. {(debt.OwedMinor > 0 ? $"You still owe {Naira.Format(debt.OwedMinor)}." : "You owe nothing now.")} " +
            $"Reason: {reason}", ct: ct);
        return debt;
    }
}
