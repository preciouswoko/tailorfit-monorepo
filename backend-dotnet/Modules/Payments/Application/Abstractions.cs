using TailorFit.BuildingBlocks.Application;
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

    /// <summary>Returns part or all of a captured payment to the customer.</summary>
    Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken ct = default);

    /// <summary>What the provider says about a refund it accepted earlier.</summary>
    Task<ProviderRefundResult> GetRefundAsync(string providerRefundId, CancellationToken ct = default);
}

/// <summary>
/// Sends money to tailors' and riders' bank accounts (Paystack Transfers today). Kept apart from checkout so another
/// provider can take payouts without taking payments.
/// </summary>
public interface IPayoutProvider
{
    /// <summary>Used in ledger account names, for example "paystack".</summary>
    string Name { get; }

    bool IsConfigured { get; }

    /// <summary>Banks money can be sent to in this currency, or null when the provider couldn't be reached.</summary>
    Task<IReadOnlyList<ProviderBank>?> ListBanksAsync(string currency, CancellationToken ct = default);

    /// <summary>Asks the bank whose account this is. Outcome Succeeded carries the holder's name; Failed means no such account.</summary>
    Task<ProviderAccountLookup> ResolveAccountAsync(string accountNumber, string bankCode, CancellationToken ct = default);

    /// <summary>Registers the account as a transfer recipient and returns its code, or null when refused or unreachable.</summary>
    Task<string?> CreateRecipientAsync(string accountName, string accountNumber, string bankCode, string currency, CancellationToken ct = default);

    /// <summary>Sends a transfer. Sending the same reference again never pays twice.</summary>
    Task<ProviderTransferResult> TransferAsync(ProviderTransferRequest request, CancellationToken ct = default);

    /// <summary>What happened to the transfer with this reference. NotFound means the provider never received it.</summary>
    Task<ProviderTransferResult> VerifyTransferAsync(string reference, CancellationToken ct = default);
}

/// <summary>How a provider call ended. Unreachable means we don't know: retry or check later, never assume.</summary>
public enum ProviderOutcome
{
    Succeeded,
    Pending,
    Failed,
    NotFound,
    Unreachable
}

public sealed record ProviderBank(string Code, string Name);

public sealed record ProviderAccountLookup(ProviderOutcome Outcome, string? AccountName);

public sealed record ProviderTransferRequest(string Reference, string RecipientCode, long AmountMinor, string Currency, string Reason);

public sealed record ProviderTransferResult(ProviderOutcome Outcome, string? TransferCode, string? Detail);

public sealed record ProviderRefundRequest(string PaymentReference, long AmountMinor, string Currency, string Note);

public sealed record ProviderRefundResult(ProviderOutcome Outcome, string? RefundId, string? Detail);

/// <param name="CallbackUrl">Where the payer lands after paying; null uses the configured default.</param>
public sealed record ProviderCheckoutRequest(
    string Reference, string Email, long AmountMinor, string Currency, string OrderId, string? CallbackUrl = null);

public sealed record ProviderCheckout(string AuthorizationUrl, string? AccessCode);

/// <summary>
/// What the provider says about a reference. Only <see cref="Succeeded"/> means the money arrived. A charge on a
/// subscription plan (Premium, T25) also names the plan and the provider's customer. <see cref="PremiumUserId"/> is
/// the user id our server put in a Premium checkout's metadata, as the provider reports it back.
/// </summary>
public sealed record ProviderTransaction(
    string Reference, bool Succeeded, bool Failed, string Status, long AmountMinor, string Currency, string? ProviderTransactionId,
    DateTimeOffset? PaidAtUtc, string? PlanCode = null, string? CustomerCode = null, string? CustomerId = null,
    string? PremiumUserId = null, bool IsNotFound = false)
{
    public static ProviderTransaction NotFound(string reference) =>
        new(reference, false, false, "not_found", 0, string.Empty, null, null, IsNotFound: true);
}

/// <summary>
/// <see cref="IsChargeSucceeded"/> marks payments worth settling. For transfer events <see cref="Reference"/> is the
/// payout's reference; for refund events it is the refunded payment's reference. Each is re-checked with the provider's
/// API before anything changes; the rest are acknowledged and ignored.
/// </summary>
public sealed record ProviderWebhookEvent(
    string Type, string? Reference, bool IsChargeSucceeded, bool IsTransfer = false, bool IsRefund = false,
    string? SubscriptionCode = null, string? ProviderRefundId = null)
{
    /// <summary>A subscription or invoice event: only prompts a reload of <see cref="SubscriptionCode"/> from the provider.</summary>
    public bool IsSubscription => SubscriptionCode is not null;
}

/// <summary>
/// Recurring billing for TailorFit Premium (T25): Paystack plans and subscriptions today. Charges themselves are
/// confirmed with <see cref="IPaymentProvider.VerifyAsync"/> like any other payment.
/// </summary>
public interface ISubscriptionProvider
{
    string Name { get; }

    bool IsConfigured { get; }

    /// <summary>Makes a monthly plan at this price and returns its code, or null when refused or unreachable.</summary>
    Task<string?> CreateMonthlyPlanAsync(string name, long amountMinor, string currency, CancellationToken ct = default);

    /// <summary>Starts a hosted checkout that charges now and subscribes the customer to the plan.</summary>
    Task<ProviderCheckout?> StartSubscriptionCheckoutAsync(ProviderSubscriptionCheckoutRequest request, CancellationToken ct = default);

    /// <summary>The subscription with this code. Outcome NotFound when the provider doesn't know it, Unreachable when we can't tell.</summary>
    Task<ProviderSubscriptionLookup> FindSubscriptionAsync(string subscriptionCode, CancellationToken ct = default);

    /// <summary>The customer's subscriptions, newest first, or null when the provider couldn't be reached.</summary>
    Task<IReadOnlyList<ProviderSubscription>?> ListCustomerSubscriptionsAsync(string customerId, CancellationToken ct = default);

    /// <summary>Turns renewal off. Succeeded, Failed (refused) or Unreachable.</summary>
    Task<ProviderOutcome> DisableSubscriptionAsync(string subscriptionCode, string emailToken, CancellationToken ct = default);

    /// <summary>A page where the customer changes the card used for renewals, or null.</summary>
    Task<string?> ManageLinkAsync(string subscriptionCode, CancellationToken ct = default);
}

public sealed record ProviderSubscriptionCheckoutRequest(string Reference, string Email, string PlanCode, long AmountMinor, string Currency, string UserId);

/// <summary>A provider subscription. <see cref="Status"/> is the provider's own word, for example "active" or "attention".</summary>
public sealed record ProviderSubscription(
    string Code, string Status, string? PlanCode, string? EmailToken, DateTimeOffset? NextPaymentAtUtc, string? CustomerCode, string? CustomerId,
    DateTimeOffset? CreatedAtUtc);

public sealed record ProviderSubscriptionLookup(ProviderOutcome Outcome, ProviderSubscription? Subscription);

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

    /// <summary>One account's balance (debits positive), such as what a tailor owes (T29).</summary>
    Task<long> AccountBalanceAsync(string account, CancellationToken ct = default);

    /// <summary>The latest entries on one account with their transactions, newest first.</summary>
    Task<IReadOnlyList<(LedgerTransaction Transaction, LedgerEntry Entry)>> EntriesForAccountAsync(
        string account, int limit, CancellationToken ct = default);

    /// <summary>Accounts under this prefix with a positive balance and when they last moved, largest first.</summary>
    Task<IReadOnlyList<(string Account, long Balance, DateTimeOffset LastMovementAtUtc)>> PositiveBalancesAsync(
        string accountPrefix, int limit, CancellationToken ct = default);

    /// <summary>What postings of this kind took out of the order's escrow, net of what they put back.</summary>
    Task<long> EscrowDebitsAsync(string orderId, LedgerTransactionKind kind, CancellationToken ct = default);

    /// <summary>Which of these idempotency keys are already posted.</summary>
    Task<IReadOnlySet<string>> ExistingKeysAsync(IReadOnlyCollection<string> keys, CancellationToken ct = default);

    /// <summary>Orders whose escrow still holds money, oldest posting first.</summary>
    Task<IReadOnlyList<string>> OrdersHoldingEscrowAsync(int limit, int skip = 0, CancellationToken ct = default);
    Task<IReadOnlyList<(LedgerTransaction Transaction, LedgerEntry Entry)>> EntriesForOrderAsync(string orderId, CancellationToken ct = default);

    /// <summary>What every order's escrow holds together, and how many orders hold some.</summary>
    Task<(long HeldMinor, int Orders)> EscrowTotalsAsync(CancellationToken ct = default);

    /// <summary>Everything reconciliation compares. Fine at launch volumes; page by date when it grows.</summary>
    Task<ReconciliationData> LoadForReconciliationAsync(CancellationToken ct = default);
}

public sealed record ReconciliationData(
    IReadOnlyList<Payment> Payments,
    IReadOnlyList<(string TransactionId, string Kind, string? PaymentId, long Sum, long Debits, long TaxCredits)> Transactions,
    IReadOnlyList<(string OrderId, long Balance)> EscrowBalances,
    IReadOnlyList<(string OrderId, long Captured)> EscrowCaptured,
    IReadOnlyList<(string OrderId, long EscrowMinor)> QueuedRefunds,
    IReadOnlyList<(string UserId, long Balance)> PayableBalances,
    IReadOnlyList<(string UserId, long Owed)> PayoutsOutstanding);

/// <summary>When each tailor was last asked to pay what they owe.</summary>
public interface ITailorDebtReminders
{
    Task<IReadOnlyDictionary<string, DateTimeOffset>> LastSentAsync(IReadOnlyCollection<string> tailorUserIds, CancellationToken ct = default);
    Task RecordSentAsync(string tailorUserId, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>Payouts, refunds, payout bank accounts and the freeze switch (T24).</summary>
public interface IPayoutRepository
{
    /// <summary>The freeze switch, tracked; a default (not frozen) one is added when none exists yet.</summary>
    Task<PayoutControl> GetControlAsync(CancellationToken ct = default);

    Task<PayoutAccount?> FindAccountAsync(string userId, CancellationToken ct = default);
    Task<Payout?> FindPayoutAsync(string payoutId, CancellationToken ct = default);
    Task<Payout?> FindPayoutByReferenceAsync(string reference, CancellationToken ct = default);

    Task<(IReadOnlyList<Payout> Items, int Total)> SearchPayoutsAsync(
        string? userId, PayoutStatus? status, PageRequest page, CancellationToken ct = default);

    /// <summary>Ids of payouts in these states not touched since <paramref name="before"/>, oldest first.</summary>
    Task<IReadOnlyList<string>> ListPayoutIdsAsync(
        IReadOnlyCollection<PayoutStatus> statuses, DateTimeOffset before, int limit, int skip = 0, CancellationToken ct = default);

    Task<Refund?> FindRefundAsync(string refundId, CancellationToken ct = default);

    Task<(IReadOnlyList<Refund> Items, int Total)> SearchRefundsAsync(
        string? orderId, RefundStatus? status, PageRequest page, CancellationToken ct = default);

    /// <summary>Payout counts and amounts by payee kind and state, summed in the database.</summary>
    Task<IReadOnlyList<PayoutTotalRow>> PayoutTotalsAsync(CancellationToken ct = default);

    /// <summary>Refund totals since <paramref name="since"/>, summed in the database.</summary>
    Task<RefundTotals> RefundTotalsAsync(DateTimeOffset since, CancellationToken ct = default);
    Task<IReadOnlyList<Refund>> ListRefundsForOrderAsync(string orderId, CancellationToken ct = default);
    Task<IReadOnlyList<Payout>> ListPayoutsForOrderAsync(string orderId, CancellationToken ct = default);

    /// <summary>Ids of refunds in these states not touched since <paramref name="before"/>, oldest first.</summary>
    Task<IReadOnlyList<string>> ListRefundIdsAsync(
        IReadOnlyCollection<RefundStatus> statuses, DateTimeOffset before, int limit, int skip = 0, CancellationToken ct = default);

    /// <summary>Refunds of this payment the provider hasn't finished yet.</summary>
    Task<IReadOnlyList<string>> ListOpenRefundIdsForPaymentAsync(string paymentReference, CancellationToken ct = default);

    /// <summary>Escrow reserved by refunds that are queued but not yet posted to the ledger.</summary>
    Task<long> QueuedRefundEscrowAsync(string orderId, CancellationToken ct = default);

    /// <summary>Escrow already refunded (or queued for refund) against this specific payment.</summary>
    Task<long> RefundedEscrowForPaymentAsync(string paymentId, CancellationToken ct = default);

    Task<bool> RefundExistsAsync(string idempotencyKey, CancellationToken ct = default);

    /// <summary>Tax already returned (or on its way back) on this payment.</summary>
    Task<long> RefundedTaxAsync(string paymentId, CancellationToken ct = default);

    /// <summary>Serializes escrow-spending work for one order inside a database transaction.</summary>
    Task<T> WithOrderLockAsync<T>(string orderId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default);

    /// <summary>
    /// Inside <see cref="WithOrderLockAsync{T}"/>: also serializes work on one tailor's debt (T29), so two orders' payouts
    /// can't both keep back the same amount.
    /// </summary>
    Task LockTailorDebtAsync(string tailorUserId, CancellationToken ct = default);

    void Add(PayoutAccount account);
    void Add(Payout payout);
    void Add(Refund refund);
    void Add(LedgerTransaction transaction);

    /// <summary>Saves, or returns false when another request saved the same change first (row version or unique key).</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}
