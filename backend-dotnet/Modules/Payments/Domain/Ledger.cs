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

    /// <summary>Money held for a pre-paid wishlist gift until applied to an order or refunded to the well-wisher (liability).</summary>
    public static string Gift(string giftId) => $"{GiftPrefix}{giftId}";

    public const string GiftPrefix = "gift:";

    /// <summary>Tax collected from customers and owed to a tax authority, for example "tax:vat:ng" (liability).</summary>
    public static string TaxPayable(string taxAccount) => $"{TaxPrefix}{taxAccount.ToLowerInvariant()}";

    public const string TaxPrefix = "tax:";

    /// <summary>What TailorFit owes one tailor or rider and hasn't sent to their bank yet (liability).</summary>
    public static string Payable(string userId) => $"{PayablePrefix}{userId}";

    public const string PayablePrefix = "payable:";

    /// <summary>
    /// What a tailor owes TailorFit (asset, T29): an advance for an order they were too late to finish, or rider trips
    /// they are responsible for. Taken from their next payouts, or written off by an admin.
    /// </summary>
    public static string Receivable(string userId) => $"{ReceivablePrefix}{userId}";

    public const string ReceivablePrefix = "receivable:";

    /// <summary>
    /// TailorFit's own income: commission and service fees at release, less what it pays riders above a trip's fee
    /// (free or discounted trips). Credit-normal.
    /// </summary>
    public const string PlatformRevenue = "revenue:platform";

    /// <summary>TailorFit Premium charges (T25). Credit-normal; no order or escrow is involved.</summary>
    public const string SubscriptionRevenue = "revenue:subscriptions";

    /// <summary>Money paid straight into TailorFit's own bank account, outside any provider (asset).</summary>
    public const string CompanyBank = "bank:company";

    public static string? OrderIdOfEscrow(string account) =>
        account.StartsWith(EscrowPrefix, StringComparison.Ordinal) ? account[EscrowPrefix.Length..] : null;
}

public enum LedgerTransactionKind
{
    /// <summary>A verified payment: the provider's clearing account is debited and the order's escrow credited.</summary>
    PaymentCaptured,

    /// <summary>A rider finished a trip: their pay moves from the order's escrow (and TailorFit, above the trip's fee) to what we owe them.</summary>
    RiderEarned,

    /// <summary>The order completed: the rest of the tailor's share and TailorFit's revenue leave escrow.</summary>
    EscrowReleased,

    /// <summary>A transfer to a tailor's or rider's bank was sent: what we owe them leaves the provider balance.</summary>
    PayoutSent,

    /// <summary>The provider failed or reversed a transfer: the money is owed again.</summary>
    PayoutReversed,

    /// <summary>Money sent back to the customer's card or account from escrow, with the tax inside it.</summary>
    RefundSent,

    /// <summary>The provider failed a refund: the money is back in escrow and tax.</summary>
    RefundReversed,

    /// <summary>The fabric is with the tailor: their advance (part of their share) moves from escrow to what we owe them.</summary>
    TailorAdvance,

    /// <summary>A verified Premium charge: the provider's clearing account is debited and subscription revenue credited.</summary>
    SubscriptionCharged,

    /// <summary>
    /// A cost charged to the tailor responsible (T29): what a late tailor's cancelled order already paid out is put back in
    /// escrow for the customer's full refund, or a remake trip's rider pay. The tailor owes it (receivable).
    /// </summary>
    TailorCharged,

    /// <summary>A remake trip given back to the tailor because a wrong body scan caused the remake. TailorFit bears it.</summary>
    TripChargeReturned,

    /// <summary>Part of a tailor payout kept back to settle what they owe (T29).</summary>
    DebtRecovered,

    /// <summary>An admin wrote off what a tailor owes, with a reason (T29). TailorFit bears it.</summary>
    DebtWaived,

    /// <summary>The tailor paid what they owe by bank transfer, as an admin confirmed with its reference.</summary>
    DebtPaid,

    /// <summary>A well-wisher paid upfront for a wishlist item: clearing debited, gift liability credited.</summary>
    GiftFunded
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

    /// <summary>
    /// Moves funds from a pre-paid wishlist gift into an order's escrow (and tax payable) when applied to the order.
    /// Recorded as <see cref="LedgerTransactionKind.PaymentCaptured"/> so reconciliation validates the order's escrow
    /// against its succeeded payments seamlessly.
    /// </summary>
    public static LedgerTransaction CaptureFromGift(Payment payment, string giftId, DateTimeOffset now)
    {
        var lines = new List<(string, long)>
        {
            (LedgerAccounts.Gift(giftId), payment.AmountMinor),
            (LedgerAccounts.Escrow(payment.OrderId), -(payment.AmountMinor - payment.TaxMinor))
        };
        if (payment.TaxMinor > 0) lines.Add((LedgerAccounts.TaxPayable(payment.TaxAccount!), -payment.TaxMinor));

        return Post(
            LedgerTransactionKind.PaymentCaptured,
            $"capture:{payment.Id}",
            payment.OrderId,
            payment.Id,
            payment.Currency,
            $"Wishlist gift {giftId} ({payment.Reference}) applied to order {payment.OrderId}",
            lines,
            now);
    }
}

/// <summary>Wishlist gift funding postings.</summary>
public static class WishlistGiftPostings
{
    public static LedgerTransaction Funded(WishlistGift gift, DateTimeOffset now) =>
        LedgerTransaction.Post(
            LedgerTransactionKind.GiftFunded,
            $"gift:funded:{gift.Id}",
            null,
            null,
            gift.Currency,
            $"Wishlist gift {gift.Reference} funded for design {gift.DesignId}",
            [(LedgerAccounts.ProviderClearing(gift.Provider), gift.AmountMinor), (LedgerAccounts.Gift(gift.Id), -gift.AmountMinor)],
            now);
}

/// <summary>Premium (T25) postings.</summary>
public static class SubscriptionPostings
{
    public static LedgerTransaction Charged(SubscriptionCharge charge, DateTimeOffset now) =>
        LedgerTransaction.Post(
            LedgerTransactionKind.SubscriptionCharged,
            $"subscription:{charge.Id}",
            null,
            null,
            charge.Currency,
            $"Premium charge {charge.Reference} for user {charge.UserId}",
            [(LedgerAccounts.ProviderClearing(charge.Provider), charge.AmountMinor), (LedgerAccounts.SubscriptionRevenue, -charge.AmountMinor)],
            now);
}

/// <summary>The T24 postings. Each has a unique idempotency key, so posting the same event twice is refused.</summary>
public static class LedgerPostings
{
    /// <summary>
    /// A rider's pay for a finished trip. <paramref name="fromEscrowMinor"/> comes out of the order's escrow (at most the
    /// delivery money the customer paid); the rest is TailorFit's cost, debited to its revenue.
    /// </summary>
    public static LedgerTransaction RiderEarned(
        string tripId, string orderId, string riderUserId, long payMinor, long fromEscrowMinor, string currency, DateTimeOffset now)
    {
        if (payMinor <= 0 || fromEscrowMinor < 0 || fromEscrowMinor > payMinor)
            throw new ArgumentOutOfRangeException(nameof(fromEscrowMinor), "Escrow can cover at most the rider's pay.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.RiderEarned, $"rider:{tripId}", orderId, null, currency, $"Rider pay for trip {tripId} on order {orderId}",
            NonZero(
                (LedgerAccounts.Escrow(orderId), fromEscrowMinor),
                (LedgerAccounts.PlatformRevenue, payMinor - fromEscrowMinor),
                (LedgerAccounts.Payable(riderUserId), -payMinor)),
            now);
    }

    /// <summary>The fabric is with the tailor and work can start: their advance moves from escrow to what we owe them.</summary>
    public static LedgerTransaction TailorAdvance(string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "An advance must be for more than zero.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.TailorAdvance, $"advance:{orderId}", orderId, null, currency, $"Tailor advance for order {orderId}",
            [(LedgerAccounts.Escrow(orderId), amountMinor), (LedgerAccounts.Payable(tailorUserId), -amountMinor)],
            now);
    }

    /// <summary>
    /// The order completed: the rest of the tailor's share and TailorFit's revenue leave escrow. Null when there is
    /// nothing to release.
    /// </summary>
    public static LedgerTransaction? EscrowReleased(
        string orderId, string tailorUserId, long tailorMinor, long revenueMinor, string currency, DateTimeOffset now)
    {
        if (tailorMinor < 0 || revenueMinor < 0) throw new ArgumentOutOfRangeException(nameof(tailorMinor), "A release can't be negative.");
        if (tailorMinor + revenueMinor == 0) return null;
        return LedgerTransaction.Post(
            LedgerTransactionKind.EscrowReleased, $"release:{orderId}", orderId, null, currency, $"Escrow released for order {orderId}",
            NonZero(
                (LedgerAccounts.Escrow(orderId), tailorMinor + revenueMinor),
                (LedgerAccounts.Payable(tailorUserId), -tailorMinor),
                (LedgerAccounts.PlatformRevenue, -revenueMinor)),
            now);
    }

    public static LedgerTransaction PayoutSent(Payout payout, string provider, DateTimeOffset now) => LedgerTransaction.Post(
        LedgerTransactionKind.PayoutSent, $"payout:{payout.Reference}", payout.OrderId, null, payout.Currency,
        $"Payout {payout.Id} ({payout.Reference})",
        [(LedgerAccounts.Payable(payout.UserId), payout.AmountMinor), (LedgerAccounts.ProviderClearing(provider), -payout.AmountMinor)],
        now);

    public static LedgerTransaction PayoutReversed(Payout payout, string provider, DateTimeOffset now) => LedgerTransaction.Post(
        LedgerTransactionKind.PayoutReversed, $"payout-reversal:{payout.Reference}", payout.OrderId, null, payout.Currency,
        $"Payout {payout.Id} ({payout.Reference}) failed",
        [(LedgerAccounts.ProviderClearing(provider), payout.AmountMinor), (LedgerAccounts.Payable(payout.UserId), -payout.AmountMinor)],
        now);

    public static LedgerTransaction RefundSent(Refund refund, string provider, DateTimeOffset now)
    {
        var sourceAccount = refund.Kind == RefundKind.WishlistGift
            ? LedgerAccounts.Gift(refund.OrderId)
            : LedgerAccounts.Escrow(refund.OrderId);
        return LedgerTransaction.Post(
            LedgerTransactionKind.RefundSent, $"refund:{refund.Id}:{refund.Attempts}",
            refund.Kind == RefundKind.WishlistGift ? null : refund.OrderId,
            refund.Kind == RefundKind.WishlistGift ? null : refund.PaymentId,
            refund.Currency,
            refund.Kind == RefundKind.WishlistGift
                ? $"Refund {refund.Id} for wishlist gift {refund.OrderId}"
                : $"Refund {refund.Id} for order {refund.OrderId}",
            NonZero(
                (sourceAccount, refund.EscrowMinor),
                (refund.TaxAccount is null ? LedgerAccounts.PlatformRevenue : LedgerAccounts.TaxPayable(refund.TaxAccount), refund.TaxMinor),
                (LedgerAccounts.ProviderClearing(provider), -refund.AmountMinor)),
            now);
    }

    public static LedgerTransaction RefundReversed(Refund refund, string provider, DateTimeOffset now)
    {
        var sourceAccount = refund.Kind == RefundKind.WishlistGift
            ? LedgerAccounts.Gift(refund.OrderId)
            : LedgerAccounts.Escrow(refund.OrderId);
        return LedgerTransaction.Post(
            LedgerTransactionKind.RefundReversed, $"refund-reversal:{refund.Id}:{refund.Attempts}",
            refund.Kind == RefundKind.WishlistGift ? null : refund.OrderId,
            refund.Kind == RefundKind.WishlistGift ? null : refund.PaymentId,
            refund.Currency,
            refund.Kind == RefundKind.WishlistGift
                ? $"Refund {refund.Id} for wishlist gift {refund.OrderId} failed"
                : $"Refund {refund.Id} for order {refund.OrderId} failed",
            NonZero(
                (LedgerAccounts.ProviderClearing(provider), refund.AmountMinor),
                (sourceAccount, -refund.EscrowMinor),
                (refund.TaxAccount is null ? LedgerAccounts.PlatformRevenue : LedgerAccounts.TaxPayable(refund.TaxAccount), -refund.TaxMinor)),
            now);
    }

    /// <summary>
    /// The customer cancelled because the tailor was late (T29): what the order already paid out (the tailor's advance
    /// and riders' trips) goes back into escrow, so the customer is refunded in full, and the tailor owes it.
    /// </summary>
    public static LedgerTransaction LateTailorCharged(string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A charge must be for more than zero.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.TailorCharged, $"charge:late:{orderId}", orderId, null, currency,
            $"Late tailor: order {orderId} refunded in full, charged to the tailor",
            [(LedgerAccounts.Receivable(tailorUserId), amountMinor), (LedgerAccounts.Escrow(orderId), -amountMinor)],
            now);
    }

    /// <summary>A rider trip the tailor is responsible for (T29): TailorFit pays the rider, the tailor owes it.</summary>
    public static LedgerTransaction TripChargedToTailor(
        string tripId, string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A charge must be for more than zero.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.TailorCharged, TripChargeKey(tripId), orderId, null, currency,
            $"Trip {tripId} on order {orderId} charged to the tailor",
            [(LedgerAccounts.Receivable(tailorUserId), amountMinor), (LedgerAccounts.PlatformRevenue, -amountMinor)],
            now);
    }

    public static string TripChargeKey(string tripId) => $"charge:trip:{tripId}";

    public static string TripChargeReturnKey(string tripId) => $"uncharge:trip:{tripId}";

    /// <summary>
    /// Gives a charged trip back to the tailor: <paramref name="offDebtMinor"/> comes off what they still owe, and the rest,
    /// which they had already paid, is owed to them.
    /// </summary>
    public static LedgerTransaction TripChargeReturned(
        string tripId, string orderId, string tailorUserId, long amountMinor, long offDebtMinor, string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A return must be for more than zero.");
        if (offDebtMinor < 0 || offDebtMinor > amountMinor) throw new ArgumentOutOfRangeException(nameof(offDebtMinor));
        return LedgerTransaction.Post(
            LedgerTransactionKind.TripChargeReturned, TripChargeReturnKey(tripId), orderId, null, currency,
            $"Trip {tripId} on order {orderId} given back: the body scan was wrong",
            NonZero(
                (LedgerAccounts.PlatformRevenue, amountMinor),
                (LedgerAccounts.Receivable(tailorUserId), -offDebtMinor),
                (LedgerAccounts.Payable(tailorUserId), -(amountMinor - offDebtMinor))),
            now);
    }

    /// <summary>Keeps part of a tailor's earning to settle what they owe (T29); one per earning.</summary>
    public static LedgerTransaction DebtRecovered(
        string earningKey, string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A recovery must be for more than zero.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.DebtRecovered, $"recover:{earningKey}", orderId, null, currency,
            $"Kept from {earningKey} towards what the tailor owes",
            [(LedgerAccounts.Payable(tailorUserId), amountMinor), (LedgerAccounts.Receivable(tailorUserId), -amountMinor)],
            now);
    }

    /// <summary>An admin writes off part or all of what a tailor owes (T29).</summary>
    public static LedgerTransaction DebtWaived(string waiverId, string tailorUserId, long amountMinor, string currency, string reason, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A waiver must be for more than zero.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.DebtWaived, $"waive:{waiverId}", null, null, currency,
            $"Written off for tailor {tailorUserId}: {(reason.Length > 200 ? reason[..200] : reason)}",
            [(LedgerAccounts.PlatformRevenue, amountMinor), (LedgerAccounts.Receivable(tailorUserId), -amountMinor)],
            now);
    }

    /// <summary>A tailor's bank transfer towards what they owe; one per transfer reference.</summary>
    public static LedgerTransaction DebtPaid(string tailorUserId, long amountMinor, string currency, string reference, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A payment must be for more than zero.");
        return LedgerTransaction.Post(
            LedgerTransactionKind.DebtPaid, $"debtpaid:{reference.ToLowerInvariant()}", null, null, currency,
            $"Paid by tailor {tailorUserId} by bank transfer, reference {reference}",
            [(LedgerAccounts.CompanyBank, amountMinor), (LedgerAccounts.Receivable(tailorUserId), -amountMinor)],
            now);
    }

    private static List<(string, long)> NonZero(params (string Account, long AmountMinor)[] lines) =>
        lines.Where(l => l.AmountMinor != 0).ToList();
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
