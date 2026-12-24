using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>
/// An admin confirms that a wrong body scan caused a remake, so TailorFit pays the order's remake trips instead of the
/// tailor. Trips finished later are never charged (<see cref="OrderEscrow"/>); trips already charged are given back here:
/// first off what the tailor owes, the rest as a payout. Safe to repeat: each trip is given back once.
/// </summary>
public sealed class ConfirmScanFault(
    IScanFaults scanFaults, ICompletedTrips trips, IPayoutRepository payouts, ILedgerQueries ledger, IAuditLog audit,
    INotificationPublisher notifications, TimeProvider clock)
{
    public const int MaxReasonLength = 300;

    /// <summary>Bringing the fabric home after a late order is the tailor's cost whatever the scan said.</summary>
    internal static bool CoversTrip(CompletedTrip trip) => trip.Kind != "FabricReturn";

    public async Task<Result<ScanFaultResponse>> HandleAsync(
        string adminUserId, string orderId, ConfirmScanFaultRequest request, CancellationToken ct = default)
    {
        var reason = request.Reason?.Trim() ?? string.Empty;
        if (reason.Length is 0 or > MaxReasonLength) return Error.Validation($"reason is required and at most {MaxReasonLength} characters.");

        var confirmed = await scanFaults.ConfirmAsync(orderId, request.Measurement, request.ActualCm, ct);
        if (!confirmed.IsSuccess) return confirmed.Error!;
        var finding = confirmed.Value!;

        var givenBack = await payouts.WithOrderLockAsync(orderId, token => GiveBackAsync(orderId, finding.TailorUserId, token), ct);
        if (givenBack is not { } amount) return Error.Conflict("Something changed at the same time. Try again.");

        await audit.RecordAsync(adminUserId, AuditActions.ScanFaultConfirmed, AuditSubjectTypes.Order, orderId,
            $"{request.Measurement!.Trim()} was off by {finding.OffByCm:0.#} cm; {Naira.Format(amount)} of rider trips given back. Reason: {reason}", ct);
        await notifications.NotifyUserAsync(finding.TailorUserId, "Tailor", "The body scan was wrong",
            $"We checked \"{finding.Title}\" and the body scan was wrong, so TailorFit pays the rider trips for its remake." +
            (amount > 0 ? $" We gave you back {Naira.Format(amount)}." : string.Empty), link: new NotificationLink(orderId), ct: ct);
        return new ScanFaultResponse(orderId, finding.ScannedCm, finding.OffByCm, finding.ToleranceCm, amount);
    }

    /// <summary>Inside the order lock: gives back every charged remake trip. Null when a save clashed.</summary>
    private async Task<long?> GiveBackAsync(string orderId, string tailorUserId, CancellationToken ct)
    {
        var charged = (await trips.ListForOrderAsync(orderId, ct)).Where(t => t.ChargedToTailor && CoversTrip(t)).ToList();
        var posted = await ledger.ExistingKeysAsync(
            charged.SelectMany(t => new[] { LedgerPostings.TripChargeKey(t.TripId), LedgerPostings.TripChargeReturnKey(t.TripId) }).ToList(), ct);
        var due = charged
            .Where(t => posted.Contains(LedgerPostings.TripChargeKey(t.TripId)) && !posted.Contains(LedgerPostings.TripChargeReturnKey(t.TripId)))
            .ToList();
        if (due.Count == 0) return 0;

        await payouts.LockTailorDebtAsync(tailorUserId, ct);
        var owed = Math.Max(0, await ledger.AccountBalanceAsync(LedgerAccounts.Receivable(tailorUserId), ct));
        var now = clock.GetUtcNow();
        foreach (var trip in due)
        {
            var offDebt = Math.Min(owed, trip.RiderPayMinor);
            owed -= offDebt;
            payouts.Add(LedgerPostings.TripChargeReturned(trip.TripId, orderId, tailorUserId, trip.RiderPayMinor, offDebt, trip.Currency, now));
            if (trip.RiderPayMinor > offDebt)
                payouts.Add(Payout.ForTripChargeReturn(trip.TripId, orderId, tailorUserId, trip.RiderPayMinor - offDebt, trip.Currency, now));
        }
        return await payouts.TrySaveChangesAsync(ct) ? due.Sum(t => t.RiderPayMinor) : null;
    }
}
