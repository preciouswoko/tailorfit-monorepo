namespace TailorFit.Modules.Payments.Domain;

public enum WishlistGiftStatus
{
    /// <summary>Checkout started by a well-wisher; awaiting provider confirmation.</summary>
    Pending,

    /// <summary>Paid by the well-wisher and held safely in the gift ledger account until the customer claims it.</summary>
    Funded,

    /// <summary>Applied to the customer's accepted order and moved into that order's escrow.</summary>
    Applied,

    /// <summary>Provider reported failure or amount/currency mismatch.</summary>
    Failed,

    /// <summary>Returned to the well-wisher (duplicate gift, customer returned it, or expired unclaimed).</summary>
    Refunded
}

/// <summary>
/// A well-wisher's upfront payment for a design on a customer's shared wishlist before the customer has completed
/// measurements and delivery details. Held in a dedicated ledger account (<c>gift:{Id}</c>) until applied to the
/// customer's accepted order or refunded back to the well-wisher.
/// </summary>
public sealed class WishlistGift
{
    public const int MaxDesignTitleLength = 120;
    public const int MaxFailureReasonLength = 300;
    public static readonly TimeSpan DefaultValidity = TimeSpan.FromDays(30);

    private WishlistGift() { }

    public string Id { get; private set; } = $"GFT-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomerUserId { get; private set; } = string.Empty;
    public string DesignId { get; private set; } = string.Empty;
    public string DesignTitle { get; private set; } = string.Empty;
    public string PayerName { get; private set; } = string.Empty;
    public string PayerEmail { get; private set; } = string.Empty;
    public string Provider { get; private set; } = string.Empty;

    /// <summary>Unique provider reference, prefixed TFG- so webhooks and status checks can distinguish it.</summary>
    public string Reference { get; private set; } = string.Empty;

    public long AmountMinor { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public WishlistGiftStatus Status { get; private set; }
    public string? ProviderTransactionId { get; private set; }
    public string? AuthorizationUrl { get; private set; }
    public string? FailureReason { get; private set; }

    /// <summary>Set once applied to the customer's accepted order.</summary>
    public string? OrderId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? FundedAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public DateTimeOffset? AppliedAtUtc { get; private set; }
    public DateTimeOffset? RefundedAtUtc { get; private set; }

    public static WishlistGift Start(
        string customerUserId,
        string designId,
        string designTitle,
        string provider,
        long amountMinor,
        string currency,
        GuestPayer guest,
        DateTimeOffset now)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A gift must be for more than zero.");
        var cleanTitle = designTitle.Trim();
        if (cleanTitle.Length > MaxDesignTitleLength) cleanTitle = cleanTitle[..MaxDesignTitleLength];
        return new WishlistGift
        {
            CustomerUserId = customerUserId,
            DesignId = designId,
            DesignTitle = cleanTitle,
            PayerName = guest.Name,
            PayerEmail = guest.Email,
            Provider = provider,
            Reference = $"TFG-{Guid.NewGuid():N}",
            AmountMinor = amountMinor,
            Currency = currency,
            Status = WishlistGiftStatus.Pending,
            CreatedAtUtc = now
        };
    }

    public void CheckoutReady(string authorizationUrl) => AuthorizationUrl = authorizationUrl;

    public void MarkFunded(string providerTransactionId, DateTimeOffset fundedAt)
    {
        if (Status != WishlistGiftStatus.Pending) throw new InvalidOperationException($"Gift {Id} is already {Status}.");
        Status = WishlistGiftStatus.Funded;
        ProviderTransactionId = providerTransactionId;
        FundedAtUtc = fundedAt;
        ExpiresAtUtc = fundedAt + DefaultValidity;
    }

    public void MarkFailed(string reason)
    {
        if (Status != WishlistGiftStatus.Pending) return;
        Status = WishlistGiftStatus.Failed;
        FailureReason = reason.Length > MaxFailureReasonLength ? reason[..MaxFailureReasonLength] : reason;
    }

    public void MarkApplied(string orderId, DateTimeOffset now)
    {
        if (Status != WishlistGiftStatus.Funded) throw new InvalidOperationException($"Only a funded gift can be applied, not {Status}.");
        Status = WishlistGiftStatus.Applied;
        OrderId = orderId;
        AppliedAtUtc = now;
    }

    public void MarkRefunded(DateTimeOffset now)
    {
        if (Status != WishlistGiftStatus.Funded) return;
        Status = WishlistGiftStatus.Refunded;
        RefundedAtUtc = now;
    }

    /// <summary>NDPA erasure: financial record stays, guest name and email are removed.</summary>
    public void EraseGuest()
    {
        PayerName = Payment.RemovedPayer;
        PayerEmail = Payment.RemovedPayer;
    }
}
