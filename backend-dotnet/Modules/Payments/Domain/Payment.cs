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

/// <summary>One attempt to pay for an order through a payment provider. A customer may retry, so an order can have several.</summary>
public sealed class Payment
{
    public const int MaxFailureReasonLength = 300;

    private Payment() { }

    public string Id { get; private set; } = $"PAY-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;
    public string CustomerUserId { get; private set; } = string.Empty;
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

    public static Payment Start(
        string orderId, string customerUserId, string provider, long amountMinor, string currency, DateTimeOffset now,
        long taxMinor = 0, string? taxAccount = null)
    {
        if (amountMinor <= 0) throw new ArgumentOutOfRangeException(nameof(amountMinor), "A payment must be for more than zero.");
        if (taxMinor < 0 || taxMinor >= amountMinor || (taxMinor > 0 && string.IsNullOrWhiteSpace(taxAccount)))
            throw new ArgumentOutOfRangeException(nameof(taxMinor), "Tax must be part of the amount and name its tax.");
        return new Payment
        {
            OrderId = orderId,
            CustomerUserId = customerUserId,
            Provider = provider,
            Reference = $"TF-{Guid.NewGuid():N}",
            AmountMinor = amountMinor,
            TaxMinor = taxMinor,
            TaxAccount = taxMinor > 0 ? taxAccount : null,
            Currency = currency,
            Status = PaymentStatus.Pending,
            CreatedAtUtc = now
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
}
