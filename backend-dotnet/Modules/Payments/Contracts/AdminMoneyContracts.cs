namespace TailorFit.Modules.Payments.Contracts;

/// <summary>
/// The money totals the admin Payouts &amp; Refunds screen shows, in minor units (kobo). Pending payouts are every payout
/// not yet confirmed paid (queued, held, sending, sent or failed). Refunds in the last 30 days count everything except
/// failed refunds.
/// </summary>
public record MoneySummaryResponse(
    string Currency,
    long EscrowHeldMinor,
    int OrdersHoldingEscrow,
    PayoutTotals TailorPayouts,
    PayoutTotals RiderPayouts,
    int HeldPayouts,
    int FailedPayouts,
    long RefundedLast30DaysMinor,
    int RefundsLast30Days,
    int RefundsInFlight,
    int FailedRefunds,
    bool PayoutsFrozen,
    DateTimeOffset GeneratedAtUtc);

/// <summary>Payouts to one kind of payee that aren't paid yet.</summary>
public record PayoutTotals(long PendingMinor, int PendingCount);
