namespace TailorFit.Modules.Payments.Domain;

public enum RefundKind
{
    /// <summary>The order was cancelled: everything still in escrow goes back, with the tax inside it.</summary>
    Cancellation,

    /// <summary>An admin gave part or all of the money back (for example to settle a dispute).</summary>
    Admin,

    /// <summary>The delivery-extras buffer nobody used, returned when the order completes.</summary>
    ExtrasBuffer,

    /// <summary>An unclaimed, duplicate, surplus or returned wishlist gift sent back to the well-wisher.</summary>
    WishlistGift
}

public enum RefundStatus
{
    /// <summary>Waiting to be sent (payouts frozen, or the next worker run).</summary>
    Queued,

    /// <summary>Booked in the ledger and handed to the provider; the outcome isn't known yet.</summary>
    Sending,

    /// <summary>The provider accepted it and is returning the money.</summary>
    Pending,

    /// <summary>The provider says the money is back with the customer.</summary>
    Processed,

    /// <summary>The provider refused or failed it. The money is back in escrow; an admin can retry.</summary>
    Failed
}

/// <summary>
/// Money returned to the customer against their payment. <see cref="AmountMinor"/> is what they get back;
/// <see cref="EscrowMinor"/> comes out of the order's escrow and <see cref="TaxMinor"/> out of the tax collected with it.
/// The ledger is posted when it is sent, so a queued refund only reserves escrow.
/// </summary>
public sealed class Refund
{
    public const int MaxReasonLength = 500;

    private Refund() { }

    public string Id { get; private set; } = $"RF-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;
    public string PaymentId { get; private set; } = string.Empty;
    public string PaymentReference { get; private set; } = string.Empty;
    public RefundKind Kind { get; private set; }

    /// <summary>Unique, so the same business event never queues two refunds ("extras:{orderId}", "cancel:{paymentId}", or one per admin request).</summary>
    public string IdempotencyKey { get; private set; } = string.Empty;

    public long AmountMinor { get; private set; }
    public long EscrowMinor { get; private set; }
    public long TaxMinor { get; private set; }
    public string? TaxAccount { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public string Reason { get; private set; } = string.Empty;

    /// <summary>The admin who asked for it; null when the platform did (cancellation, extras buffer).</summary>
    public string? RequestedByUserId { get; private set; }

    public RefundStatus Status { get; private set; }
    public int Attempts { get; private set; }
    public string? ProviderRefundId { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? ProcessedAtUtc { get; private set; }

    public static Refund Create(
        Payment payment, RefundKind kind, string idempotencyKey, long escrowMinor, long taxMinor, string reason, string? requestedByUserId,
        DateTimeOffset now)
    {
        if (payment.Status != PaymentStatus.Succeeded) throw new InvalidOperationException("Only a succeeded payment can be refunded.");
        if (escrowMinor < 0 || taxMinor < 0 || escrowMinor + taxMinor <= 0)
            throw new ArgumentOutOfRangeException(nameof(escrowMinor), "A refund must be for more than zero.");
        if (taxMinor > 0 && payment.TaxAccount is null) throw new InvalidOperationException("This payment carried no tax to refund.");

        return new Refund
        {
            OrderId = payment.OrderId,
            PaymentId = payment.Id,
            PaymentReference = payment.Reference,
            Kind = kind,
            IdempotencyKey = idempotencyKey,
            AmountMinor = escrowMinor + taxMinor,
            EscrowMinor = escrowMinor,
            TaxMinor = taxMinor,
            TaxAccount = taxMinor > 0 ? payment.TaxAccount : null,
            Currency = payment.Currency,
            Reason = reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason,
            RequestedByUserId = requestedByUserId,
            Status = RefundStatus.Queued,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    /// <summary>Returns money held in a wishlist gift account back to the well-wisher's original payment.</summary>
    public static Refund ForWishlistGift(
        WishlistGift gift, string idempotencyKey, long amountMinor, string reason, DateTimeOffset now)
    {
        if (amountMinor <= 0 || amountMinor > gift.AmountMinor)
            throw new ArgumentOutOfRangeException(nameof(amountMinor), "A gift refund must be within the funded gift amount.");
        return new Refund
        {
            OrderId = gift.Id,
            PaymentId = gift.Id,
            PaymentReference = gift.Reference,
            Kind = RefundKind.WishlistGift,
            IdempotencyKey = idempotencyKey,
            AmountMinor = amountMinor,
            EscrowMinor = amountMinor,
            TaxMinor = 0,
            TaxAccount = null,
            Currency = gift.Currency,
            Reason = reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason,
            RequestedByUserId = null,
            Status = RefundStatus.Queued,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
    }

    public void StartSending(DateTimeOffset now)
    {
        if (Status != RefundStatus.Queued) throw new InvalidOperationException($"Only a queued refund can be sent, not {Status}.");
        Status = RefundStatus.Sending;
        Attempts++;
        FailureReason = null;
        UpdatedAtUtc = now;
    }

    public void MarkPending(string? providerRefundId, DateTimeOffset now)
    {
        if (Status != RefundStatus.Sending) return;
        Status = RefundStatus.Pending;
        ProviderRefundId = providerRefundId ?? ProviderRefundId;
        UpdatedAtUtc = now;
    }

    public bool MarkProcessed(DateTimeOffset now)
    {
        if (Status is not (RefundStatus.Sending or RefundStatus.Pending)) return false;
        Status = RefundStatus.Processed;
        ProcessedAtUtc = now;
        UpdatedAtUtc = now;
        return true;
    }

    /// <summary>True when this changed the refund; the caller then posts the reversal for this attempt.</summary>
    public bool MarkFailed(string reason, DateTimeOffset now)
    {
        if (Status is not (RefundStatus.Sending or RefundStatus.Pending)) return false;
        Status = RefundStatus.Failed;
        FailureReason = reason.Length > MaxReasonLength ? reason[..MaxReasonLength] : reason;
        UpdatedAtUtc = now;
        return true;
    }

    public void AttachProviderRefundId(string providerRefundId, DateTimeOffset now)
    {
        if (Status == RefundStatus.Sending && ProviderRefundId is null && !string.IsNullOrWhiteSpace(providerRefundId))
        {
            ProviderRefundId = providerRefundId;
            UpdatedAtUtc = now;
        }
    }

    public string? Retry(DateTimeOffset now)
    {
        if (Status != RefundStatus.Failed) return $"Only a failed refund can be retried; this one is {Status}.";
        Status = RefundStatus.Queued;
        ProviderRefundId = null;
        UpdatedAtUtc = now;
        return null;
    }
}
