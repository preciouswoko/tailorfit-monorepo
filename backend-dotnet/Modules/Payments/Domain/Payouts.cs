namespace TailorFit.Modules.Payments.Domain;

public enum PayeeRole
{
    Tailor,
    Rider
}

public enum PayoutStatus
{
    /// <summary>Waiting to be sent. <see cref="Payout.BlockedReason"/> says why when something stops it, such as no bank account yet.</summary>
    Queued,

    /// <summary>An admin is holding it; it is sent only after they resume it.</summary>
    Held,

    /// <summary>Booked in the ledger and handed to the provider; the outcome isn't known yet.</summary>
    Sending,

    /// <summary>The provider accepted the transfer and is processing it.</summary>
    Sent,

    /// <summary>The provider confirmed the money reached the bank account.</summary>
    Paid,

    /// <summary>The provider refused, failed or reversed it. The money is owed again; an admin can retry.</summary>
    Failed
}

/// <summary>
/// Money owed to one tailor (their share of an order) or rider (their pay for a trip), and its journey to their bank.
/// Created in the same save as the ledger posting that makes the money owed, so every payout is backed by the ledger.
/// Each send attempt has its own lowercase reference, which the provider uses to refuse duplicates.
/// </summary>
public sealed class Payout
{
    public const int MaxReasonLength = 300;

    private Payout() { }

    public string Id { get; private set; } = $"PO-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public PayeeRole PayeeRole { get; private set; }
    public string OrderId { get; private set; } = string.Empty;

    /// <summary>The rider trip this pays for; null for a tailor's share.</summary>
    public string? TripId { get; private set; }

    /// <summary>Unique: "tailor:{orderId}" or "rider:{tripId}", so the same earning is never queued twice.</summary>
    public string EarningKey { get; private set; } = string.Empty;

    public long AmountMinor { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public PayoutStatus Status { get; private set; }

    /// <summary>The current attempt's reference: lowercase letters, digits and dashes, as the provider requires.</summary>
    public string Reference { get; private set; } = string.Empty;

    public int Attempts { get; private set; }
    public string? PayoutAccountId { get; private set; }

    /// <summary>The provider's recipient for the current attempt, kept so a retry goes to the same account.</summary>
    public string? RecipientCode { get; private set; }
    public string? ProviderTransferCode { get; private set; }

    /// <summary>Why a queued payout is waiting (no verified bank account, account dormant, payouts frozen...).</summary>
    public string? BlockedReason { get; private set; }

    public string? HoldReason { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? SentAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }

    public static Payout ForTailor(string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now) =>
        Create(tailorUserId, PayeeRole.Tailor, orderId, null, $"tailor:{orderId}", amountMinor, currency, now);

    public static Payout ForRider(string tripId, string orderId, string riderUserId, long amountMinor, string currency, DateTimeOffset now) =>
        Create(riderUserId, PayeeRole.Rider, orderId, tripId, $"rider:{tripId}", amountMinor, currency, now);

    private static Payout Create(
        string userId, PayeeRole role, string orderId, string? tripId, string earningKey, long amountMinor, string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A payout must be for more than zero.");
        return new Payout
        {
            UserId = userId,
            PayeeRole = role,
            OrderId = orderId,
            TripId = tripId,
            EarningKey = earningKey,
            AmountMinor = amountMinor,
            Currency = currency,
            Status = PayoutStatus.Queued,
            Reference = NewReference(),
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    /// <summary>Records why it can't be sent yet. True when the reason changed (worth saving and telling the payee).</summary>
    public bool Block(string reason, DateTimeOffset now)
    {
        if (Status != PayoutStatus.Queued || BlockedReason == reason) return false;
        BlockedReason = Trim(reason);
        UpdatedAtUtc = now;
        return true;
    }

    /// <summary>Starts a send attempt to this bank account with a fresh reference.</summary>
    public void StartSending(string payoutAccountId, string recipientCode, DateTimeOffset now)
    {
        if (Status != PayoutStatus.Queued) throw new InvalidOperationException($"Only a queued payout can be sent, not {Status}.");
        Status = PayoutStatus.Sending;
        PayoutAccountId = payoutAccountId;
        RecipientCode = recipientCode;
        Reference = NewReference();
        Attempts++;
        BlockedReason = null;
        FailureReason = null;
        SentAtUtc = now;
        UpdatedAtUtc = now;
    }

    public void MarkSent(string? transferCode, DateTimeOffset now)
    {
        if (Status != PayoutStatus.Sending) return;
        Status = PayoutStatus.Sent;
        ProviderTransferCode = transferCode ?? ProviderTransferCode;
        UpdatedAtUtc = now;
    }

    /// <summary>True when this changed the payout (it wasn't already paid).</summary>
    public bool MarkPaid(string? transferCode, DateTimeOffset now)
    {
        if (Status is not (PayoutStatus.Sending or PayoutStatus.Sent)) return false;
        Status = PayoutStatus.Paid;
        ProviderTransferCode = transferCode ?? ProviderTransferCode;
        PaidAtUtc = now;
        UpdatedAtUtc = now;
        return true;
    }

    /// <summary>True when this changed the payout; the caller then posts the reversal for this attempt.</summary>
    public bool MarkFailed(string reason, DateTimeOffset now)
    {
        if (Status is not (PayoutStatus.Sending or PayoutStatus.Sent)) return false;
        Status = PayoutStatus.Failed;
        FailureReason = Trim(reason);
        UpdatedAtUtc = now;
        return true;
    }

    public string? Hold(string reason, DateTimeOffset now)
    {
        if (Status != PayoutStatus.Queued) return $"Only a queued payout can be held; this one is {Status}.";
        Status = PayoutStatus.Held;
        HoldReason = Trim(reason);
        UpdatedAtUtc = now;
        return null;
    }

    /// <summary>Puts a held or failed payout back in the queue.</summary>
    public string? Resume(DateTimeOffset now)
    {
        if (Status is not (PayoutStatus.Held or PayoutStatus.Failed)) return $"Only a held or failed payout can be resumed; this one is {Status}.";
        Status = PayoutStatus.Queued;
        HoldReason = null;
        BlockedReason = null;
        UpdatedAtUtc = now;
        return null;
    }

    private static string NewReference() => $"tfpo-{Guid.NewGuid():N}";

    private static string Trim(string reason) => reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason;
}

/// <summary>
/// Where a tailor's or rider's money goes. Verified means the provider resolved the account number at the bank (the
/// name it returned is stored) and accepted it as a transfer recipient. One account per user; changing it replaces it
/// and restarts the cooling-off period before payouts go there.
/// </summary>
public sealed class PayoutAccount
{
    private PayoutAccount() { }

    public string Id { get; private set; } = $"BA-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public string BankCode { get; private set; } = string.Empty;
    public string BankName { get; private set; } = string.Empty;
    public string AccountNumber { get; private set; } = string.Empty;

    /// <summary>The account holder's name as the bank reports it.</summary>
    public string AccountName { get; private set; } = string.Empty;

    public string RecipientCode { get; private set; } = string.Empty;
    public string Currency { get; private set; } = "NGN";
    public DateTimeOffset VerifiedAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public string MaskedAccountNumber => AccountNumber.Length <= 4 ? AccountNumber : $"******{AccountNumber[^4..]}";

    public static PayoutAccount Verified(
        string userId, string bankCode, string bankName, string accountNumber, string accountName, string recipientCode, string currency,
        DateTimeOffset now) => new PayoutAccount
        {
            UserId = userId,
            CreatedAtUtc = now
        }.Replace(bankCode, bankName, accountNumber, accountName, recipientCode, currency, now);

    public PayoutAccount Replace(
        string bankCode, string bankName, string accountNumber, string accountName, string recipientCode, string currency, DateTimeOffset now)
    {
        BankCode = bankCode;
        BankName = bankName;
        AccountNumber = accountNumber;
        AccountName = accountName;
        RecipientCode = recipientCode;
        Currency = currency;
        VerifiedAtUtc = now;
        return this;
    }

    /// <summary>When money may first be sent here: a stolen login can't redirect payouts at once.</summary>
    public DateTimeOffset PayableFrom(TimeSpan coolingOff) => VerifiedAtUtc + coolingOff;
}

/// <summary>
/// The incident switch (Ops runbook): while frozen, no transfer or refund leaves TailorFit. The ledger keeps recording
/// what is owed, and everything queued goes out once an admin unfreezes. One row.
/// </summary>
public sealed class PayoutControl
{
    public const string SingletonId = "payouts";
    public const int MaxReasonLength = 500;

    private PayoutControl() { }

    public string Id { get; private set; } = SingletonId;
    public bool IsFrozen { get; private set; }
    public string? Reason { get; private set; }
    public string? ChangedByUserId { get; private set; }
    public DateTimeOffset? ChangedAtUtc { get; private set; }

    public static PayoutControl Default() => new();

    public void Set(bool frozen, string reason, string adminUserId, DateTimeOffset now)
    {
        IsFrozen = frozen;
        Reason = reason;
        ChangedByUserId = adminUserId;
        ChangedAtUtc = now;
    }
}

/// <summary>How a completed order's escrow is shared out (T24). Pure arithmetic, in minor units.</summary>
public static class EscrowRelease
{
    /// <summary>
    /// From what is left in escrow: the unused delivery-extras buffer goes back to the customer first, then the tailor
    /// gets their share of the garment price before tax (capped by what is left), and TailorFit keeps the rest
    /// (commission, service fee and the rider commission). A partial refund given earlier therefore reduces TailorFit's
    /// part before the tailor's.
    /// </summary>
    public static (long ExtrasRefundMinor, long TailorMinor, long RevenueMinor) Split(
        long availableMinor, long garmentNetMinor, int tailorShareBps, long extrasBufferMinor)
    {
        if (availableMinor <= 0) return (0, 0, 0);
        var extras = Math.Clamp(extrasBufferMinor, 0, availableMinor);
        var rest = availableMinor - extras;
        var tailor = Math.Min(Share(garmentNetMinor, tailorShareBps), rest);
        return (extras, tailor, rest - tailor);
    }

    /// <summary>Basis points of an amount, rounded half away from zero, never negative.</summary>
    public static long Share(long amountMinor, int bps) =>
        Math.Max(0, (long)Math.Round(amountMinor * (decimal)bps / 10_000m, MidpointRounding.AwayFromZero));

    /// <summary>
    /// How much of a rider's pay comes out of the order's escrow: at most what the customer paid for delivery (before
    /// tax) less what earlier trips already took, and never more than escrow holds. TailorFit covers the rest.
    /// </summary>
    public static long RiderPayFromEscrow(long payMinor, long deliveryNetMinor, long alreadyTakenMinor, long availableMinor) =>
        Math.Max(0, Math.Min(payMinor, Math.Min(deliveryNetMinor - alreadyTakenMinor, availableMinor)));

    /// <summary>The tax that goes with refunding <paramref name="netMinor"/> of escrow, in the payment's proportion.</summary>
    public static long TaxOnNet(long netMinor, long paymentAmountMinor, long paymentTaxMinor)
    {
        var paymentNet = paymentAmountMinor - paymentTaxMinor;
        return paymentNet <= 0 ? 0 : (long)Math.Round(netMinor * (decimal)paymentTaxMinor / paymentNet, MidpointRounding.AwayFromZero);
    }

    /// <summary>The tax inside a gross refund, in the same proportion as the payment's tax.</summary>
    public static long TaxInside(long grossMinor, long paymentAmountMinor, long paymentTaxMinor) =>
        paymentAmountMinor <= 0 ? 0 : (long)Math.Round(grossMinor * (decimal)paymentTaxMinor / paymentAmountMinor, MidpointRounding.AwayFromZero);
}
