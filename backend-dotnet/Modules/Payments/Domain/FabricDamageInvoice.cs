namespace TailorFit.Modules.Payments.Domain;

public enum FabricInvoiceStatus
{
    /// <summary>Sent to the tailor or rider; some or all of it is still owed.</summary>
    Unpaid,

    /// <summary>An admin recorded payments covering the whole amount.</summary>
    Paid,

    /// <summary>An admin cancelled what was left, with a reason.</summary>
    Waived
}

/// <summary>
/// A bill to the tailor or rider whose fault damaged or lost a customer's fabric, under the Fabric Care and Liability
/// Agreement they accepted (its version and time are copied here as the record). They pay TailorFit by bank transfer
/// quoting the invoice number; nothing is taken from their payouts. Admins record payments and can waive the rest.
/// </summary>
public sealed class FabricDamageInvoice
{
    public const int MaxReasonLength = 1000;
    public const int MaxReferenceLength = 100;
    public const long MaxAmountMinor = 10_000_000_00;
    public const int DefaultDueDays = 14;
    public const int MaxDueDays = 90;

    private FabricDamageInvoice() { }

    public string Id { get; private set; } = $"FDI-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;
    public string UserId { get; private set; } = string.Empty;
    public PayeeRole PayeeRole { get; private set; }

    /// <summary>The trip a rider held the fabric on; null for a tailor.</summary>
    public string? TripId { get; private set; }

    public long AmountMinor { get; private set; }
    public long PaidMinor { get; private set; }
    public string Currency { get; private set; } = "NGN";
    public FabricInvoiceStatus Status { get; private set; }

    /// <summary>What happened and why this person is at fault, as they are told.</summary>
    public string Reason { get; private set; } = string.Empty;

    public string AgreementVersion { get; private set; } = string.Empty;
    public DateTimeOffset AgreementAcceptedAtUtc { get; private set; }
    public string IssuedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; private set; }
    public DateTimeOffset DueAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>The bank transfer reference of the latest payment recorded.</summary>
    public string? PaymentReference { get; private set; }

    public string? SettledByUserId { get; private set; }
    public DateTimeOffset? SettledAtUtc { get; private set; }
    public string? WaiveReason { get; private set; }

    public long OutstandingMinor => Status == FabricInvoiceStatus.Unpaid ? AmountMinor - PaidMinor : 0;

    /// <summary>Returns null and an error message when a value is out of range.</summary>
    public static (FabricDamageInvoice? Invoice, string? Error) Issue(
        string orderId, string userId, PayeeRole role, string? tripId, long amountMinor, string currency, string reason,
        string agreementVersion, DateTimeOffset agreementAcceptedAtUtc, string adminUserId, int dueInDays, DateTimeOffset now)
    {
        if (amountMinor is <= 0 or > MaxAmountMinor)
            return (null, $"amountMinor must be more than zero and at most {MaxAmountMinor}.");
        if (dueInDays is < 1 or > MaxDueDays) return (null, $"dueInDays must be from 1 to {MaxDueDays}.");
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxReasonLength)
            return (null, $"Give a reason (max {MaxReasonLength} characters).");

        return (new FabricDamageInvoice
        {
            OrderId = orderId,
            UserId = userId,
            PayeeRole = role,
            TripId = tripId,
            AmountMinor = amountMinor,
            Currency = currency,
            Status = FabricInvoiceStatus.Unpaid,
            Reason = reason.Trim(),
            AgreementVersion = agreementVersion,
            AgreementAcceptedAtUtc = agreementAcceptedAtUtc,
            IssuedByUserId = adminUserId,
            IssuedAtUtc = now,
            DueAtUtc = now.AddDays(dueInDays),
            UpdatedAtUtc = now
        }, null);
    }

    /// <summary>Records money received by bank transfer. Returns why it was refused, or null.</summary>
    public string? RecordPayment(long amountMinor, string reference, string adminUserId, DateTimeOffset now)
    {
        if (Status != FabricInvoiceStatus.Unpaid) return $"This invoice is {Status}; nothing is owed.";
        if (amountMinor <= 0 || amountMinor > OutstandingMinor) return $"amountMinor must be more than zero and at most {OutstandingMinor}.";

        PaidMinor += amountMinor;
        PaymentReference = reference;
        UpdatedAtUtc = now;
        if (PaidMinor == AmountMinor) Settle(FabricInvoiceStatus.Paid, adminUserId, now);
        return null;
    }

    /// <summary>Cancels what is still owed. Returns why it was refused, or null.</summary>
    public string? Waive(string reason, string adminUserId, DateTimeOffset now)
    {
        if (Status != FabricInvoiceStatus.Unpaid) return $"This invoice is {Status}; nothing is owed.";
        WaiveReason = reason;
        UpdatedAtUtc = now;
        Settle(FabricInvoiceStatus.Waived, adminUserId, now);
        return null;
    }

    private void Settle(FabricInvoiceStatus status, string adminUserId, DateTimeOffset now)
    {
        Status = status;
        SettledByUserId = adminUserId;
        SettledAtUtc = now;
    }
}
