namespace TailorFit.Modules.Payments.Domain;

public enum PaymentStatus
{
    /// <summary>Checkout started; the customer hasn't paid, or the provider hasn't confirmed it yet.</summary>
    Pending,

    /// <summary>The provider confirmed the full amount. The money is held in the order's escrow.</summary>
    Succeeded,

    /// <summary>The provider says the charge failed, or the amount or currency didn't match.</summary>
    Failed
}

/// <summary>Someone other than the order's customer who pays for it, for example from a shared wishlist. They need no account.</summary>
public sealed record GuestPayer
{
    public const int MaxNameLength = 80;
    public const int MaxEmailLength = 254;

    private GuestPayer(string name, string email)
    {
        Name = name;
        Email = email;
    }

    public string Name { get; }
    public string Email { get; }

    /// <summary>A trimmed copy, or the first problem with it.</summary>
    public static (GuestPayer? Payer, string? Problem) Create(string? name, string? email)
    {
        var cleanName = string.Join(' ', new string((name ?? string.Empty).Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var cleanEmail = email?.Trim() ?? string.Empty;
        if (cleanName.Length is 0 or > MaxNameLength) return (null, $"payerName is required (max {MaxNameLength} characters).");
        if (cleanEmail.Length > MaxEmailLength || !System.Net.Mail.MailAddress.TryCreate(cleanEmail, out var parsed)
            || parsed.Address != cleanEmail || !parsed.Host.Contains('.'))
            return (null, "payerEmail must be a valid email address.");
        return (new GuestPayer(cleanName, cleanEmail), null);
    }
}

/// <summary>One attempt to pay for an order through a payment provider. A customer may retry, so an order can have several.</summary>
public sealed class Payment
{
    public const int MaxFailureReasonLength = 300;

    private Payment() { }

    public string Id { get; private set; } = $"PAY-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;

    /// <summary>The order's customer, also when someone else pays.</summary>
    public string CustomerUserId { get; private set; } = string.Empty;

    /// <summary>The name the guest who paid gave (not checked); null when the customer pays for their own order.</summary>
    public string? PayerName { get; private set; }
    public string? PayerEmail { get; private set; }
    public bool IsFromGuest => PayerEmail is not null;
    public string Provider { get; private set; } = string.Empty;

    /// <summary>Our reference, sent to the provider. Unique; letters, digits and dashes only.</summary>
    public string Reference { get; private set; } = string.Empty;

    /// <summary>The gross amount the customer pays, tax included.</summary>
    public long AmountMinor { get; private set; }

    /// <summary>The tax inside <see cref="AmountMinor"/>, copied from the order's checkout; recorded separately in the ledger.</summary>
    public long TaxMinor { get; private set; }

    /// <summary>Which tax <see cref="TaxMinor"/> belongs to, for example "VAT:NG"; null when no tax applies.</summary>
    public string? TaxAccount { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public PaymentStatus Status { get; private set; }
    public string? ProviderTransactionId { get; private set; }
    public string? AuthorizationUrl { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? PaidAtUtc { get; private set; }

    /// <summary>Links either a gift-funded payment or the customer's balance top-up to the wishlist gift used.</summary>
    public string? WishlistGiftId { get; private set; }

    /// <summary>True when this payment moved funds from a pre-paid wishlist gift rather than a direct checkout.</summary>
    public bool IsFromWishlistGift { get; private set; }

    public static Payment Start(
        string orderId, string customerUserId, string provider, long amountMinor, string currency, DateTimeOffset now,
        long taxMinor = 0, string? taxAccount = null, GuestPayer? guest = null, string? wishlistGiftId = null)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A payment must be for more than zero.");
        if (taxMinor < 0 || taxMinor >= amountMinor || (taxMinor > 0 && string.IsNullOrWhiteSpace(taxAccount)))
            throw new ArgumentOutOfRangeException(nameof(taxMinor), "Tax must be part of the amount and name its tax.");
        return new Payment
        {
            OrderId = orderId,
            CustomerUserId = customerUserId,
            PayerName = guest?.Name,
            PayerEmail = guest?.Email,
            Provider = provider,
            Reference = $"TF-{Guid.NewGuid():N}",
            AmountMinor = amountMinor,
            TaxMinor = taxMinor,
            TaxAccount = taxMinor > 0 ? taxAccount : null,
            Currency = currency,
            Status = PaymentStatus.Pending,
            CreatedAtUtc = now,
            WishlistGiftId = wishlistGiftId,
            IsFromWishlistGift = false
        };
    }

    /// <summary>
    /// Creates an already-succeeded order payment backed by a funded <see cref="WishlistGift"/> so escrow, payouts,
    /// reconciliation and cancellation refunds treat it identically to any other guest payment.
    /// </summary>
    public static Payment FromWishlistGift(
        WishlistGift gift, string orderId, long amountMinor, long taxMinor, string? taxAccount, DateTimeOffset now)
    {
        if (gift.Status != WishlistGiftStatus.Funded)
            throw new InvalidOperationException($"Only a funded wishlist gift can fund an order, not {gift.Status}.");
        if (amountMinor <= 0 || amountMinor > gift.AmountMinor)
            throw new ArgumentOutOfRangeException(nameof(amountMinor), "Gift payment must be within the funded gift amount.");
        if (taxMinor < 0 || taxMinor >= amountMinor || (taxMinor > 0 && string.IsNullOrWhiteSpace(taxAccount)))
            throw new ArgumentOutOfRangeException(nameof(taxMinor), "Tax must be part of the amount and name its tax.");
        return new Payment
        {
            OrderId = orderId,
            CustomerUserId = gift.CustomerUserId,
            PayerName = gift.PayerName,
            PayerEmail = gift.PayerEmail,
            Provider = gift.Provider,
            Reference = gift.Reference,
            ProviderTransactionId = gift.ProviderTransactionId,
            AmountMinor = amountMinor,
            TaxMinor = taxMinor,
            TaxAccount = taxMinor > 0 ? taxAccount : null,
            Currency = gift.Currency,
            Status = PaymentStatus.Succeeded,
            CreatedAtUtc = now,
            PaidAtUtc = gift.FundedAtUtc ?? now,
            WishlistGiftId = gift.Id,
            IsFromWishlistGift = true
        };
    }

    public void CheckoutReady(string authorizationUrl) => AuthorizationUrl = authorizationUrl;

    public void MarkSucceeded(string providerTransactionId, DateTimeOffset paidAt)
    {
        if (Status != PaymentStatus.Pending) throw new InvalidOperationException($"Payment {Id} is already {Status}.");
        Status = PaymentStatus.Succeeded;
        ProviderTransactionId = providerTransactionId;
        PaidAtUtc = paidAt;
    }

    public void MarkFailed(string reason)
    {
        if (Status != PaymentStatus.Pending) return;
        Status = PaymentStatus.Failed;
        FailureReason = reason.Length > MaxFailureReasonLength ? reason[..MaxFailureReasonLength] : reason;
    }

    /// <summary>What replaces a guest's name and email when the customer's account is deleted.</summary>
    public const string RemovedPayer = "[removed]";

    /// <summary>The payment stays as a financial record; the guest's name and email go.</summary>
    public void EraseGuest()
    {
        if (!IsFromGuest) return;
        PayerName = RemovedPayer;
        PayerEmail = RemovedPayer;
    }
}
