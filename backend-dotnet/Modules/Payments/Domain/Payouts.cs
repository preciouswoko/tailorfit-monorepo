namespace TailorFit.Modules.Payments.Domain;

public enum PayeeRole
{
    Tailor,
    Rider
}

/// <summary>What a payout pays for.</summary>
public enum PayoutPurpose
{
    /// <summary>A rider's pay for one finished trip.</summary>
    TripPay,

    /// <summary>The tailor's part payment, sent once the fabric is with them and work can start.</summary>
    TailorAdvance,

    /// <summary>The rest of the tailor's share, sent when the customer has the finished garment.</summary>
    TailorBalance,

    /// <summary>A remake trip the tailor had paid for, given back because the body scan was wrong.</summary>
    TripChargeReturn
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
/// Money owed to one tailor (the advance or the balance of their share of an order) or rider (their pay for a trip), and
/// its journey to their bank.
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
    public PayoutPurpose Purpose { get; private set; }

    /// <summary>The rider trip this pays for; null for a tailor's share.</summary>
    public string? TripId { get; private set; }

    /// <summary>Unique: "advance:{orderId}", "tailor:{orderId}", "rider:{tripId}" or "uncharge:{tripId}", so the same earning is never queued twice.</summary>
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

    /// <summary>The tailor's part payment once the fabric is with them.</summary>
    public static Payout ForTailorAdvance(string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now) =>
        Create(tailorUserId, PayeeRole.Tailor, PayoutPurpose.TailorAdvance, orderId, null, $"advance:{orderId}", amountMinor, currency, now);

    /// <summary>The rest of the tailor's share when the order completes.</summary>
    public static Payout ForTailor(string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now) =>
        Create(tailorUserId, PayeeRole.Tailor, PayoutPurpose.TailorBalance, orderId, null, $"tailor:{orderId}", amountMinor, currency, now);

    /// <summary>A remake trip already taken from the tailor's pay, given back.</summary>
    public static Payout ForTripChargeReturn(string tripId, string orderId, string tailorUserId, long amountMinor, string currency, DateTimeOffset now) =>
        Create(tailorUserId, PayeeRole.Tailor, PayoutPurpose.TripChargeReturn, orderId, null, $"uncharge:{tripId}", amountMinor, currency, now);

    public static Payout ForRider(string tripId, string orderId, string riderUserId, long amountMinor, string currency, DateTimeOffset now) =>
        Create(riderUserId, PayeeRole.Rider, PayoutPurpose.TripPay, orderId, tripId, $"rider:{tripId}", amountMinor, currency, now);

    private static Payout Create(
        string userId, PayeeRole role, PayoutPurpose purpose, string orderId, string? tripId, string earningKey, long amountMinor,
        string currency, DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A payout must be for more than zero.");
        return new Payout
        {
            UserId = userId,
            PayeeRole = role,
            Purpose = purpose,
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
    public bool MarkFailed(string reason, DateTimeOffset now, bool allowFromPaid = false)
    {
        if (Status is not (PayoutStatus.Sending or PayoutStatus.Sent) && !(allowFromPaid && Status == PayoutStatus.Paid))
            return false;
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

    /// <summary>
    /// The account's owner deleted their TailorFit account and the 2-year retention period has ended (T41b): only the
    /// bank and the last four digits stay, enough to match old payouts to bank statements.
    /// </summary>
    public void RedactForRetention()
    {
        AccountNumber = MaskedAccountNumber;
        AccountName = string.Empty;
        RecipientCode = string.Empty;
    }

    /// <summary>When money may first be sent here: a stolen login can't redirect payouts at once.</summary>
    public DateTimeOffset PayableFrom(TimeSpan coolingOff) => VerifiedAtUtc + coolingOff;
}

/// <summary>
/// Platform payout settings, one row. The incident switch (Ops runbook): while frozen, no transfer or refund leaves
/// TailorFit; the ledger keeps recording what is owed, and everything queued goes out once an admin unfreezes. The
/// tailor advance: the part of a tailor's share paid once the fabric is with them (default 70%), the rest on completion.
/// </summary>
public sealed class PayoutControl
{
    public const string SingletonId = "payouts";
    public const int MaxReasonLength = 500;
    public const int DefaultTailorAdvanceBps = 7_000;

    private PayoutControl() { }

    public string Id { get; private set; } = SingletonId;
    public bool IsFrozen { get; private set; }
    public string? Reason { get; private set; }
    public string? ChangedByUserId { get; private set; }
    public DateTimeOffset? ChangedAtUtc { get; private set; }

    /// <summary>Basis points of the tailor's share paid as the advance: 7000 is 70%, 0 turns advances off.</summary>
    public int TailorAdvanceBps { get; private set; } = DefaultTailorAdvanceBps;

    public string? TailorAdvanceChangedByUserId { get; private set; }
    public DateTimeOffset? TailorAdvanceChangedAtUtc { get; private set; }

    public static PayoutControl Default() => new();

    /// <summary>Applies to advances paid from now on; advances already paid stay as they are.</summary>
    public void SetTailorAdvance(int bps, string adminUserId, DateTimeOffset now)
    {
        if (bps is < 0 or > 10_000) throw new ArgumentOutOfRangeException(nameof(bps), "The advance must be between 0% and 100%.");
        TailorAdvanceBps = bps;
        TailorAdvanceChangedByUserId = adminUserId;
        TailorAdvanceChangedAtUtc = now;
    }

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
    /// gets the rest of their share of the garment price before tax (their share less the advance already paid to them,
    /// capped by what is left), and TailorFit keeps the remainder (commission, service fee and the rider commission). A
    /// partial refund given earlier therefore reduces TailorFit's part before the tailor's.
    /// <paramref name="tailorDiscountMinor"/> is a discount the tailor gave with their own code, taken off their share.
    /// </summary>
    public static (long ExtrasRefundMinor, long TailorMinor, long RevenueMinor) Split(
        long availableMinor, long garmentNetMinor, int tailorShareBps, long extrasBufferMinor, long tailorPaidMinor = 0,
        long tailorDiscountMinor = 0)
    {
        if (availableMinor <= 0) return (0, 0, 0);
        var extras = Math.Clamp(extrasBufferMinor, 0, availableMinor);
        var rest = availableMinor - extras;
        var tailor = Math.Clamp(TailorShare(garmentNetMinor, tailorShareBps, tailorDiscountMinor) - tailorPaidMinor, 0, rest);
        return (extras, tailor, rest - tailor);
    }

    /// <summary>
    /// The tailor's advance: <paramref name="advanceBps"/> of their share of the garment price before tax, never more
    /// than escrow holds beyond the delivery-extras buffer.
    /// </summary>
    public static long TailorAdvance(
        long garmentNetMinor, int tailorShareBps, int advanceBps, long availableMinor, long extrasBufferMinor,
        long tailorDiscountMinor = 0) =>
        Math.Clamp(Share(TailorShare(garmentNetMinor, tailorShareBps, tailorDiscountMinor), advanceBps), 0, Math.Max(0, availableMinor - Math.Max(0, extrasBufferMinor)));

    /// <summary>The tailor's share of the garment price before tax, less the discount they gave with their own code.</summary>
    private static long TailorShare(long garmentNetMinor, int tailorShareBps, long tailorDiscountMinor) =>
        Math.Max(0, Share(garmentNetMinor, tailorShareBps) - tailorDiscountMinor);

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

/// <summary>When a tailor was last asked to pay what they owe, so the reminder repeats at a steady pace.</summary>
public sealed class TailorDebtReminder
{
    private TailorDebtReminder() { }

    public string TailorUserId { get; private set; } = string.Empty;
    public DateTimeOffset LastSentAtUtc { get; private set; }

    public static TailorDebtReminder Create(string tailorUserId, DateTimeOffset now) => new() { TailorUserId = tailorUserId, LastSentAtUtc = now };

    public void SentAgain(DateTimeOffset now) => LastSentAtUtc = now;
}
