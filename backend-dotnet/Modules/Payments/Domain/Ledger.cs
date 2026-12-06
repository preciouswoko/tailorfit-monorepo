namespace TailorFit.Modules.Payments.Domain;

/// <summary>
/// Account names in the double-entry ledger. Debits are positive and credits negative, so every transaction sums to zero.
/// Assets (money we hold at a provider) carry debit balances; what we owe (escrow for an order) carries credit balances.
/// </summary>
public static class LedgerAccounts
{
    /// <summary>Money a provider collected for us and hasn't settled to the bank yet (asset).</summary>
    public static string ProviderClearing(string provider) => $"clearing:{provider.ToLowerInvariant()}";

    /// <summary>Money held for one order until it is released to the tailor or refunded (liability).</summary>
    public static string Escrow(string orderId) => $"escrow:{orderId}";

    public const string EscrowPrefix = "escrow:";

    /// <summary>Tax collected from customers and owed to a tax authority, for example "tax:vat:ng" (liability).</summary>
    public static string TaxPayable(string taxAccount) => $"{TaxPrefix}{taxAccount.ToLowerInvariant()}";

    public const string TaxPrefix = "tax:";

    public static string? OrderIdOfEscrow(string account) =>
        account.StartsWith(EscrowPrefix, StringComparison.Ordinal) ? account[EscrowPrefix.Length..] : null;
}

public enum LedgerTransactionKind
{
    /// <summary>A verified payment: the provider's clearing account is debited and the order's escrow credited.</summary>
    PaymentCaptured
}

/// <summary>A balanced group of ledger entries. Append-only: corrections are new transactions, never edits.</summary>
public sealed class LedgerTransaction
{
    public const int MaxIdempotencyKeyLength = 64;

    private readonly List<LedgerEntry> _entries = [];

    private LedgerTransaction() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public LedgerTransactionKind Kind { get; private set; }

    /// <summary>Unique. Posting the same business event twice is refused by the database.</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public string? OrderId { get; private set; }
    public string? PaymentId { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public string Description { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public IReadOnlyList<LedgerEntry> Entries => _entries;

    /// <summary>Throws when the entries don't balance: a ledger that doesn't sum to zero is a bug, not user input.</summary>
    public static LedgerTransaction Post(
        LedgerTransactionKind kind, string idempotencyKey, string? orderId, string? paymentId, string currency, string description,
        IReadOnlyList<(string Account, long AmountMinor)> lines, DateTimeOffset now)
    {
        if (lines.Count < 2) throw new InvalidOperationException("A ledger transaction needs at least two entries.");
        if (lines.Any(l => l.AmountMinor == 0)) throw new InvalidOperationException("Ledger entries can't be zero.");
        if (lines.Sum(l => l.AmountMinor) != 0) throw new InvalidOperationException("Ledger entries must sum to zero.");

        var transaction = new LedgerTransaction
        {
            Kind = kind,
            IdempotencyKey = idempotencyKey,
            OrderId = orderId,
            PaymentId = paymentId,
            Currency = currency,
            Description = description,
            CreatedAtUtc = now
        };
        foreach (var (account, amount) in lines)
            transaction._entries.Add(LedgerEntry.Create(transaction.Id, account, amount));
        return transaction;
    }

    /// <summary>
    /// A verified payment at its gross amount: the provider's clearing account is debited with everything the customer
    /// paid; the tax inside it is credited to the tax account and the rest to the order's escrow. Provider fees are
    /// booked separately at settlement (T17), never netted here.
    /// </summary>
    public static LedgerTransaction Capture(Payment payment, DateTimeOffset now)
    {
        var lines = new List<(string, long)>
        {
            (LedgerAccounts.ProviderClearing(payment.Provider), payment.AmountMinor),
            (LedgerAccounts.Escrow(payment.OrderId), -(payment.AmountMinor - payment.TaxMinor))
        };
        if (payment.TaxMinor > 0) lines.Add((LedgerAccounts.TaxPayable(payment.TaxAccount!), -payment.TaxMinor));

        return Post(
            LedgerTransactionKind.PaymentCaptured,
            $"capture:{payment.Id}",
            payment.OrderId,
            payment.Id,
            payment.Currency,
            $"Payment {payment.Reference} for order {payment.OrderId}",
            lines,
            now);
    }
}

public sealed class LedgerEntry
{
    private LedgerEntry() { }

    public long Id { get; private set; }
    public string TransactionId { get; private set; } = string.Empty;
    public string Account { get; private set; } = string.Empty;

    /// <summary>Debit positive, credit negative, in kobo.</summary>
    public long AmountMinor { get; private set; }

    internal static LedgerEntry Create(string transactionId, string account, long amountMinor) =>
        new() { TransactionId = transactionId, Account = account, AmountMinor = amountMinor };
}
