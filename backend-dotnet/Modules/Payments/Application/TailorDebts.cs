using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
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

/// <summary>Every tailor who owes TailorFit money, largest debt first, so finance can follow up.</summary>
public sealed class ListTailorDebtors(ILedgerQueries ledger, ITailorDebtReminders reminders, IUserDirectory users)
{
    public const int MaxListed = 200;

    public async Task<IReadOnlyList<TailorDebtorResponse>> HandleAsync(CancellationToken ct = default)
    {
        var debts = await ledger.PositiveBalancesAsync(LedgerAccounts.ReceivablePrefix, MaxListed, ct);
        var ids = debts.Select(d => TailorOf(d.Account)).ToList();
        if (ids.Count == 0) return [];
        var names = (await users.GetContactsAsync(ids, ct)).ToDictionary(c => c.UserId, c => c.FullName, StringComparer.Ordinal);
        var reminded = await reminders.LastSentAsync(ids, ct);
        return debts.Select(d =>
        {
            var id = TailorOf(d.Account);
            return new TailorDebtorResponse(id, names.GetValueOrDefault(id), d.Balance, d.LastMovementAtUtc,
                reminded.TryGetValue(id, out var at) ? at : null);
        }).ToList();
    }

    internal static string TailorOf(string account) => account[LedgerAccounts.ReceivablePrefix.Length..];
}

/// <summary>
/// An admin records a bank transfer a tailor made towards what they owe, for tailors with no more payouts to take it from.
/// The same transfer reference can't be recorded twice. Audit-logged; the tailor is told.
/// </summary>
public sealed class RecordTailorDebtPayment(
    IPayoutRepository payouts, ILedgerQueries ledger, GetTailorDebt debts, IAuditLog audit, INotificationPublisher notifications, TimeProvider clock)
{
    public const int MaxReferenceLength = 80;

    public async Task<Result<TailorDebtResponse>> HandleAsync(
        string adminUserId, string tailorUserId, RecordTailorDebtPaymentRequest request, CancellationToken ct = default)
    {
        var reference = request.Reference?.Trim() ?? string.Empty;
        if (reference.Length is 0 or > MaxReferenceLength)
            return Error.Validation($"Give the bank transfer reference (max {MaxReferenceLength} characters).");
        if (request.AmountMinor is not > 0) return Error.Validation("amountMinor must be more than zero.");
        var amount = request.AmountMinor.Value;

        var refusal = await payouts.WithOrderLockAsync($"debt-payment:{tailorUserId}", async token =>
        {
            await payouts.LockTailorDebtAsync(tailorUserId, token);
            var owed = await ledger.AccountBalanceAsync(LedgerAccounts.Receivable(tailorUserId), token);
            if (owed <= 0) return Error.Conflict("This tailor owes nothing.");
            if (amount > owed) return Error.Validation($"amountMinor can't be more than what is owed ({owed}).");

            var payment = LedgerPostings.DebtPaid(tailorUserId, amount, "NGN", reference, clock.GetUtcNow());
            if ((await ledger.ExistingKeysAsync([payment.IdempotencyKey], token)).Count > 0)
                return Error.Conflict("That transfer reference is already recorded.");
            payouts.Add(payment);
            return await payouts.TrySaveChangesAsync(token) ? null : Error.Conflict("Something changed at the same time. Try again.");
        }, ct);
        if (refusal is not null) return refusal;

        var debt = await debts.HandleAsync(tailorUserId, ct);
        await audit.RecordAsync(adminUserId, AuditActions.TailorDebtPaymentRecorded, AuditSubjectTypes.TailorDebt, tailorUserId,
            $"{Naira.Format(amount)} received, reference {reference}; {Naira.Format(debt.OwedMinor)} still owed.", ct);
        await notifications.NotifyUserAsync(tailorUserId, "Tailor", "Transfer received",
            $"Thank you. We received {Naira.Format(amount)} towards what you owe. " +
            (debt.OwedMinor > 0 ? $"You still owe {Naira.Format(debt.OwedMinor)}." : "You owe nothing now."), ct: ct);
        return debt;
    }
}

/// <summary>
/// Runs hourly. What a tailor owes is normally taken from their next payouts. When nothing has been taken for
/// <see cref="QuietFor"/>, they have probably stopped working with TailorFit: they are emailed the amount and how to
/// pay, and admins are told, again every <see cref="QuietFor"/> until it is settled.
/// </summary>
public sealed class TailorDebtReminderSweep(
    ILedgerQueries ledger, ITailorDebtReminders reminders, INotificationPublisher notifications, FabricInvoiceOptions options)
{
    public static readonly TimeSpan QuietFor = TimeSpan.FromDays(14);

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var before = now - QuietFor;
        var quiet = (await ledger.PositiveBalancesAsync(LedgerAccounts.ReceivablePrefix, ListTailorDebtors.MaxListed, ct))
            .Where(d => d.LastMovementAtUtc <= before)
            .Select(d => (TailorUserId: ListTailorDebtors.TailorOf(d.Account), d.Balance))
            .ToList();
        if (quiet.Count == 0) return 0;

        var lastSent = await reminders.LastSentAsync(quiet.Select(q => q.TailorUserId).ToList(), ct);
        var sent = 0;
        foreach (var (tailorUserId, owed) in quiet.Where(q => !lastSent.TryGetValue(q.TailorUserId, out var at) || at <= before))
        {
            // Recorded first: if sending then fails, a reminder is missed rather than sent every hour.
            await reminders.RecordSentAsync(tailorUserId, now, ct);
            await notifications.NotifyUserAsync(tailorUserId, "Tailor", "You owe TailorFit",
                $"You owe {Naira.Format(owed)} and no payout has covered it in {QuietFor.TotalDays:0} days. Please pay by bank transfer, quoting {tailorUserId}." +
                (string.IsNullOrWhiteSpace(options.PayTo) ? " Support will send you the account details." : $" Pay to: {options.PayTo}") +
                " If you disagree, contact support.", sendEmail: true, ct: ct);
            await notifications.NotifyRoleAsync("Admin", "Tailor debt not recovered",
                $"Tailor {tailorUserId} owes {Naira.Format(owed)} and no payout has covered it in {QuietFor.TotalDays:0} days. We asked them to pay by transfer. " +
                "Record the transfer, or write the debt off.", ct: ct);
            sent++;
        }
        return sent;
    }
}
