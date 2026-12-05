namespace TailorFit.Modules.Payments.Contracts;

public record PaymentCheckoutResponse(
    string PaymentId, string Reference, string Provider, string AuthorizationUrl, string? AccessCode, long AmountMinor, string Currency);

public record PaymentResponse(
    string PaymentId,
    string OrderId,
    string Reference,
    string Provider,
    string Status,
    long AmountMinor,
    string Currency,
    string? FailureReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? PaidAtUtc);

public record LedgerEntryResponse(string TransactionId, string Kind, string Account, long AmountMinor, string Description, DateTimeOffset CreatedAtUtc);

public record OrderMoneyResponse(
    string OrderId, string OrderStatus, long PriceMinor, long EscrowBalanceMinor, IReadOnlyList<PaymentResponse> Payments, IReadOnlyList<LedgerEntryResponse> Ledger);

public record ReconciliationMismatch(string Kind, string? OrderId, string? PaymentId, string Detail);

public record ReconciliationReport(
    DateTimeOffset GeneratedAtUtc,
    int PaymentsChecked,
    int LedgerTransactionsChecked,
    long EscrowHeldMinor,
    IReadOnlyList<ReconciliationMismatch> Mismatches);

/// <summary>For payouts and refunds (T17): how much is held for an order.</summary>
public interface IEscrow
{
    /// <summary>The order's escrow balance in kobo (credits minus debits on its escrow account).</summary>
    Task<long> GetBalanceAsync(string orderId, CancellationToken ct = default);
}
