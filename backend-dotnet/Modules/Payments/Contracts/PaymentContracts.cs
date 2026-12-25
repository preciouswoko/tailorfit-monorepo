using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Payments.Contracts;

/// <summary>AmountMinor is the order's tax-inclusive checkout total; TaxMinor is the tax inside it.</summary>
public record PaymentCheckoutResponse(
    string PaymentId, string Reference, string Provider, string AuthorizationUrl, string? AccessCode, long AmountMinor, string Currency,
    long TaxMinor);

public record PaymentResponse(
    string PaymentId,
    string OrderId,
    string Reference,
    string Provider,
    string Status,
    long AmountMinor,
    string Currency,
    long TaxMinor,
    string? FailureReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc,
    string? PaidByName = null);

/// <summary>A guest pays for one of <paramref name="CustomerUserId"/>'s orders and returns to <paramref name="ReturnUrl"/>.</summary>
public record GuestPaymentRequest(string CustomerUserId, string OrderId, string? PayerName, string? PayerEmail, string ReturnUrl);

/// <summary>Status is Pending, Succeeded or Failed.</summary>
public record GuestPaymentStatus(string Reference, string OrderId, string Status, long AmountMinor, string Currency);

/// <summary>
/// Someone without an account pays for a customer's accepted order, at the order's own total, through the same checkout,
/// verification, escrow and refunds as the customer. The caller must first check that the customer allowed it.
/// </summary>
public interface IGuestOrderPayments
{
    Task<Result<PaymentCheckoutResponse>> StartAsync(GuestPaymentRequest request, CancellationToken ct = default);

    /// <summary>A guest's payment for this customer; a pending one is first confirmed with the provider. NotFound for any other payment.</summary>
    Task<Result<GuestPaymentStatus>> GetStatusAsync(string customerUserId, string reference, CancellationToken ct = default);
}

public record LedgerEntryResponse(string TransactionId, string Kind, string Account, long AmountMinor, string Description, DateTimeOffset CreatedAtUtc);

public record OrderMoneyResponse(
    string OrderId, string OrderStatus, long PriceMinor, long TotalMinor, long TaxMinor, long EscrowBalanceMinor, IReadOnlyList<PaymentResponse> Payments,
    IReadOnlyList<LedgerEntryResponse> Ledger, IReadOnlyList<PayoutResponse>? Payouts = null, IReadOnlyList<RefundResponse>? Refunds = null);

/// <summary>A bank the payee can choose. <paramref name="Code"/> goes back in <see cref="SetPayoutAccountRequest"/>.</summary>
public record BankResponse(string Code, string Name);

/// <summary>A Nigerian bank account: the 10-digit NUBAN and the bank's code from <c>GET /api/payouts/banks</c>.</summary>
public record SetPayoutAccountRequest(string? BankCode, string? AccountNumber);

/// <summary>
/// The payee's verified bank account. The number is masked. Payouts start going here at <paramref name="PayableFromUtc"/>
/// (a cooling-off period after every change).
/// </summary>
public record PayoutAccountResponse(
    string BankCode, string BankName, string AccountNumberMasked, string AccountName, string Currency, DateTimeOffset VerifiedAtUtc,
    DateTimeOffset PayableFromUtc);

/// <summary>
/// Money owed to a tailor (Kind Tailor: their share of an order) or rider (Kind Rider: their pay for one trip). Purpose
/// is TailorAdvance (the part payment once the fabric is with the tailor), TailorBalance (the rest on completion) or
/// TripPay, or TripChargeReturn (a tailor's remake trips given back after a wrong scan). Status is Queued, Held, Sending, Sent, Paid or Failed. BlockedReason says why a queued payout is waiting.
/// </summary>
public record PayoutResponse(
    string PayoutId, string UserId, string Kind, string OrderId, string? TripId, long AmountMinor, string Currency, string Status,
    string? BlockedReason, string? HoldReason, string? FailureReason, int Attempts, DateTimeOffset CreatedAtUtc, DateTimeOffset? SentAtUtc,
    DateTimeOffset? PaidAtUtc, string Purpose);

/// <summary>
/// Money returned to the customer. Kind is Cancellation, Admin or ExtrasBuffer; Status is Queued, Sending, Pending,
/// Processed or Failed. AmountMinor is what the customer gets back, TaxMinor the tax inside it.
/// </summary>
public record RefundResponse(
    string RefundId, string OrderId, string PaymentReference, string Kind, long AmountMinor, long TaxMinor, string Currency, string Status,
    string Reason, string? FailureReason, DateTimeOffset CreatedAtUtc, DateTimeOffset? ProcessedAtUtc);

/// <summary>An admin refund. Leave <paramref name="AmountMinor"/> empty to return everything still held for the order.</summary>
public record CreateRefundRequest(long? AmountMinor, string? Reason);

/// <summary>Hold, resume or freeze: a reason is required and is audit-logged.</summary>
public record PayoutActionRequest(string? Reason);

public record SetPayoutFreezeRequest(bool Frozen, string? Reason);

public record PayoutFreezeResponse(bool Frozen, string? Reason, string? ChangedByUserId, DateTimeOffset? ChangedAtUtc);

/// <summary>The part of a tailor's share paid once the fabric is with them, as a whole percentage (0 to 100; 0 turns advances off).</summary>
public record SetTailorAdvanceRequest(int? Percent, string? Reason);

public record TailorAdvanceResponse(int Percent, string? ChangedByUserId, DateTimeOffset? ChangedAtUtc);

public record ReconciliationMismatch(string Kind, string? OrderId, string? PaymentId, string Detail);

public record ReconciliationReport(
    DateTimeOffset GeneratedAtUtc,
    int PaymentsChecked,
    int LedgerTransactionsChecked,
    long EscrowHeldMinor,
    IReadOnlyList<ReconciliationMismatch> Mismatches);

/// <summary>For other modules: how much is held for an order.</summary>
public interface IEscrow
{
    /// <summary>The order's escrow balance in kobo (credits minus debits on its escrow account).</summary>
    Task<long> GetBalanceAsync(string orderId, CancellationToken ct = default);
}

/// <summary>
/// An admin invoices the tailor or rider at fault for damaged or lost fabric. <paramref name="LiableParty"/> is
/// "Tailor" or "Rider"; a rider needs <paramref name="TripId"/>, the trip on which they held the fabric.
/// <paramref name="DueInDays"/> defaults to 14. <paramref name="RiderUserId"/> is needed only when the goods passed between
/// riders on that trip, to say which of them is at fault.
/// </summary>
public record IssueFabricInvoiceRequest(string? LiableParty, string? TripId, long? AmountMinor, string? Reason, int? DueInDays = null, string? RiderUserId = null);

/// <summary>Money the tailor or rider paid by bank transfer, with the transfer's reference.</summary>
public record RecordFabricInvoicePaymentRequest(long? AmountMinor, string? Reference);

public record FabricInvoiceResponse(
    string InvoiceId,
    string OrderId,
    string UserId,
    string LiableParty,
    string? TripId,
    long AmountMinor,
    long PaidMinor,
    long OutstandingMinor,
    string Currency,
    string Status,
    string Reason,
    string AgreementVersion,
    DateTimeOffset AgreementAcceptedAtUtc,
    DateTimeOffset IssuedAtUtc,
    DateTimeOffset DueAtUtc,
    string? PaymentReference,
    DateTimeOffset? SettledAtUtc,
    string? WaiveReason);

/// <summary>One trip of the order: the rider who confirmed collecting the fabric and when it was handed on.</summary>
public record FabricCustodyTripResponse(
    string TripId, string Kind, string Status, string? RiderUserId, DateTimeOffset? PickedUpAtUtc, DateTimeOffset? DroppedOffAtUtc,
    IReadOnlyList<string>? HolderUserIds = null);

/// <summary>Who held an order's fabric, from the handover records, and the invoices already issued for it.</summary>
public record FabricCustodyResponse(
    string OrderId,
    string OrderStatus,
    string TailorUserId,
    IReadOnlyList<FabricCustodyTripResponse> Trips,
    IReadOnlyList<FabricInvoiceResponse> Invoices);

/// <summary>
/// What a tailor owes TailorFit (T29) and its latest movements. Kind is TailorCharged (a late order's payouts or a rider
/// trip they were responsible for), DebtRecovered (kept from a payout), DebtPaid (the tailor paid
/// by bank transfer) or DebtWaived (written off by an admin).
/// AmountMinor is positive when the debt grew and negative when it shrank.
/// </summary>
public record TailorDebtResponse(string TailorUserId, long OwedMinor, string Currency, IReadOnlyList<TailorDebtEntryResponse> Entries);

public record TailorDebtEntryResponse(string Kind, string? OrderId, long AmountMinor, string Description, DateTimeOffset AtUtc);

/// <summary>A tailor who owes TailorFit money, for the admin list. LastMovementAtUtc is when the debt last grew or shrank.</summary>
public record TailorDebtorResponse(
    string TailorUserId, string? FullName, long OwedMinor, DateTimeOffset LastMovementAtUtc, DateTimeOffset? LastRemindedAtUtc);

/// <summary>Money the tailor paid by bank transfer towards what they owe, with the transfer's reference.</summary>
public record RecordTailorDebtPaymentRequest(long? AmountMinor, string? Reference);

/// <summary>
/// A true body measurement showing that the scan behind an order was wrong. <paramref name="Measurement"/> is its name, for
/// example "waistCm"; the app compares it with the scan's value.
/// </summary>
public record ConfirmScanFaultRequest(string? Measurement, double? ActualCm, string? Reason);

/// <summary><paramref name="GivenBackMinor"/>: rider trips already charged to the tailor and given back by this call.</summary>
public record ScanFaultResponse(string OrderId, double ScannedCm, double OffByCm, double ToleranceCm, long GivenBackMinor);

/// <summary>An admin writes off part or all of what a tailor owes, for example when a delay wasn't their fault.</summary>
public record WaiveTailorDebtRequest(long? AmountMinor, string? Reason);
