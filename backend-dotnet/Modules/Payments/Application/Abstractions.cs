using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>
/// A payment provider (decision 3). Paystack is one adapter in Infrastructure; another provider is another adapter.
/// Nothing outside the adapter knows the provider's API.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Stored on each payment and used in ledger account names, for example "paystack".</summary>
    string Name { get; }

    /// <summary>False when the secret key is missing. Checkout and webhooks then fail closed.</summary>
    bool IsConfigured { get; }

    /// <summary>Starts a hosted checkout. Null when the provider refused or couldn't be reached.</summary>
    Task<ProviderCheckout?> StartCheckoutAsync(ProviderCheckoutRequest request, CancellationToken ct = default);

    /// <summary>Asks the provider what happened to this reference. Null when it couldn't be reached or doesn't know it.</summary>
    Task<ProviderTransaction?> VerifyAsync(string reference, CancellationToken ct = default);

    /// <summary>Checks the webhook signature over the raw body bytes, in constant time.</summary>
    bool IsValidWebhook(ReadOnlySpan<byte> rawBody, string? signature);

    /// <summary>The event in a webhook whose signature was already checked, or null when it can't be read.</summary>
    ProviderWebhookEvent? ReadWebhook(ReadOnlySpan<byte> rawBody);
}

public sealed record ProviderCheckoutRequest(string Reference, string Email, long AmountMinor, string Currency, string OrderId);

public sealed record ProviderCheckout(string AuthorizationUrl, string? AccessCode);

/// <summary>What the provider says about a reference. Only <see cref="Succeeded"/> means the money arrived.</summary>
public sealed record ProviderTransaction(
    string Reference, bool Succeeded, bool Failed, string Status, long AmountMinor, string Currency, string? ProviderTransactionId,
    DateTimeOffset? PaidAtUtc);

/// <summary><see cref="IsChargeSucceeded"/> marks the events worth settling; the rest are acknowledged and ignored.</summary>
public sealed record ProviderWebhookEvent(string Type, string? Reference, bool IsChargeSucceeded);

public interface IPaymentRepository
{
    Task<Payment?> FindByReferenceAsync(string reference, CancellationToken ct = default);
    Task<IReadOnlyList<Payment>> ListForOrderAsync(string orderId, CancellationToken ct = default);
    Task<bool> HasSucceededAsync(string orderId, CancellationToken ct = default);
    void Add(Payment payment);
    void Add(LedgerTransaction transaction);

    /// <summary>Saves, or returns false when another request saved the same change first (row version or unique key).</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface ILedgerQueries
{
    Task<long> EscrowBalanceAsync(string orderId, CancellationToken ct = default);
    Task<IReadOnlyList<(LedgerTransaction Transaction, LedgerEntry Entry)>> EntriesForOrderAsync(string orderId, CancellationToken ct = default);

    /// <summary>Everything reconciliation compares. Fine at launch volumes; page by date when it grows.</summary>
    Task<ReconciliationData> LoadForReconciliationAsync(CancellationToken ct = default);
}

public sealed record ReconciliationData(
    IReadOnlyList<Payment> Payments,
    IReadOnlyList<(string TransactionId, string Kind, string? PaymentId, long Sum, long Debits, long TaxCredits)> Transactions,
    IReadOnlyList<(string OrderId, long Balance)> EscrowBalances);
