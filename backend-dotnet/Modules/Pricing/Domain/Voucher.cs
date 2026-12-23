using System.Text.RegularExpressions;

namespace TailorFit.Modules.Pricing.Domain;

public enum VoucherKind
{
    /// <summary>A share of the garment price.</summary>
    Percent,

    /// <summary>A fixed amount off.</summary>
    Amount
}

/// <summary>What an admin fills in for a new voucher. Money is in minor units (kobo).</summary>
public sealed record VoucherDraft(
    string? Code,
    string? Description,
    VoucherKind Kind,
    int? PercentBps,
    long? AmountMinor,
    long? MaxDiscountMinor,
    long MinOrderMinor,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset? ExpiresAtUtc,
    int? MaxUses,
    int MaxUsesPerCustomer,
    bool Listed,
    string? Reason)
{
    /// <summary>Returns the first rule this violates, or null when valid.</summary>
    public string? Validate(DateTimeOffset now)
    {
        if (!VoucherCode.IsValid(Code)) return VoucherCode.Rule;
        if (string.IsNullOrWhiteSpace(Description) || Description.Trim().Length > Voucher.MaxDescriptionLength)
            return $"description is required and at most {Voucher.MaxDescriptionLength} characters.";
        if (Kind == VoucherKind.Percent && (PercentBps is not (>= 1 and <= 10_000) || AmountMinor is not null))
            return "A Percent voucher needs percentBps from 1 to 10000 and no amountMinor.";
        if (Kind == VoucherKind.Amount && (AmountMinor is not > 0 || PercentBps is not null || MaxDiscountMinor is not null))
            return "An Amount voucher needs amountMinor above zero, and no percentBps or maxDiscountMinor.";
        if (MaxDiscountMinor is <= 0) return "maxDiscountMinor must be above zero.";
        if (MinOrderMinor < 0) return "minOrderMinor can't be negative.";
        if (ExpiresAtUtc is { } expires && (expires <= now || expires <= StartsAtUtc))
            return "expiresAtUtc must be in the future and after startsAtUtc.";
        if (MaxUses is < 1) return "maxUses must be at least 1.";
        if (MaxUsesPerCustomer is < 1 or > Voucher.MaxUsesPerCustomerLimit)
            return $"maxUsesPerCustomer must be 1 to {Voucher.MaxUsesPerCustomerLimit}.";
        if (!PricingRuleDraft.IsValidReason(Reason)) return $"reason is required and at most {PricingRule.MaxReasonLength} characters.";
        return null;
    }
}

public static partial class VoucherCode
{
    public const int MaxLength = 20;
    public const string Rule = "code must be 4 to 20 letters, numbers or hyphens.";

    /// <summary>Codes are kept in upper case, so customers can type them any way.</summary>
    public static string Normalize(string? code) => code?.Trim().ToUpperInvariant() ?? string.Empty;

    public static bool IsValid(string? code) => Pattern().IsMatch(Normalize(code));

    [GeneratedRegex(@"\A[A-Z0-9-]{4,20}\z")]
    private static partial Regex Pattern();
}

/// <summary>
/// A discount code. TailorFit's own codes work on every order and TailorFit pays for them out of its fee. A tailor's
/// code works only on orders with that tailor, who pays for it out of their share. Riders always earn the same. Its
/// terms never change: to change an offer, stop it and add another.
/// </summary>
public sealed class Voucher
{
    public const int MaxDescriptionLength = 120;
    public const int MaxUsesPerCustomerLimit = 100;

    private Voucher() { }

    public string Id { get; private set; } = $"VCH-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Code { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public VoucherKind Kind { get; private set; }
    public int? PercentBps { get; private set; }
    public long? AmountMinor { get; private set; }
    public long? MaxDiscountMinor { get; private set; }

    /// <summary>The tailor profile and account that gives and pays for it; both null for TailorFit's own codes.</summary>
    public string? TailorId { get; private set; }
    public string? TailorUserId { get; private set; }

    /// <summary>The lowest garment price it works on.</summary>
    public long MinOrderMinor { get; private set; }

    public string Currency { get; private set; } = PricingRule.DefaultCurrency;
    public DateTimeOffset StartsAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public int? MaxUses { get; private set; }

    /// <summary>Uses left for everyone together; null when there is no limit.</summary>
    public int? Remaining { get; private set; }

    public int MaxUsesPerCustomer { get; private set; }

    /// <summary>
    /// Shown in the app: TailorFit's to every customer, a tailor's to customers checking out with them. Otherwise only
    /// people who are given the code can use it.
    /// </summary>
    public bool Listed { get; private set; }

    public string Reason { get; private set; } = string.Empty;
    public string CreatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? StoppedAtUtc { get; private set; }
    public string? StoppedByUserId { get; private set; }
    public string? StopReason { get; private set; }

    /// <param name="tailor">The tailor giving it, or null for a TailorFit code.</param>
    public static Voucher Create(VoucherDraft draft, string createdByUserId, DateTimeOffset now, VoucherTailor? tailor = null)
    {
        if (draft.Validate(now) is { } problem) throw new ArgumentException(problem, nameof(draft));
        return new Voucher
        {
            Code = VoucherCode.Normalize(draft.Code),
            Description = draft.Description!.Trim(),
            TailorId = tailor?.TailorId,
            TailorUserId = tailor?.UserId,
            Kind = draft.Kind,
            PercentBps = draft.PercentBps,
            AmountMinor = draft.AmountMinor,
            MaxDiscountMinor = draft.MaxDiscountMinor,
            MinOrderMinor = draft.MinOrderMinor,
            StartsAtUtc = draft.StartsAtUtc,
            ExpiresAtUtc = draft.ExpiresAtUtc,
            MaxUses = draft.MaxUses,
            Remaining = draft.MaxUses,
            MaxUsesPerCustomer = draft.MaxUsesPerCustomer,
            Listed = draft.Listed,
            Reason = draft.Reason!.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = now
        };
    }

    /// <summary>Why this customer can't use it now, in words for the customer, or null when they can.</summary>
    public string? RefusalFor(int usesByCustomer, DateTimeOffset now)
    {
        if (StoppedAtUtc is not null || (ExpiresAtUtc is { } expires && expires <= now)) return VoucherMessages.Ended;
        if (StartsAtUtc > now) return VoucherMessages.NotStarted;
        if (Remaining is <= 0) return VoucherMessages.UsedUp;
        return usesByCustomer >= MaxUsesPerCustomer ? VoucherMessages.AlreadyUsed : null;
    }

    public bool WorksWith(string tailorUserId) => TailorUserId is null || TailorUserId == tailorUserId;

    /// <summary>What it is worth on a garment at this price, before the limit in <see cref="VoucherDiscount"/>.</summary>
    public long ValueOn(long garmentMinor)
    {
        var value = Kind == VoucherKind.Percent ? CheckoutCalculator.Percent(garmentMinor, PercentBps!.Value) : AmountMinor!.Value;
        return Math.Min(value, MaxDiscountMinor ?? long.MaxValue);
    }

    public void Take()
    {
        if (Remaining is <= 0) throw new InvalidOperationException("This voucher has no uses left.");
        Remaining--;
    }

    /// <summary>A use from a cancelled order comes back.</summary>
    public void GiveBack()
    {
        if (Remaining < MaxUses) Remaining++;
    }

    public void Stop(string byUserId, string reason, DateTimeOffset now)
    {
        if (StoppedAtUtc is not null) throw new InvalidOperationException("This voucher is already stopped.");
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        StoppedAtUtc = now;
        StoppedByUserId = byUserId;
        StopReason = reason.Trim();
    }
}

/// <summary>The tailor giving a voucher.</summary>
public sealed record VoucherTailor(string TailorId, string UserId);

public static class VoucherMessages
{
    public const string Unknown = "We don't recognise that voucher code. Check it and try again.";
    public const string Ended = "This voucher has ended.";
    public const string NotStarted = "This voucher hasn't started yet.";
    public const string UsedUp = "This voucher has been fully used.";
    public const string AlreadyUsed = "You've already used this voucher.";
    public const string OtherTailor = "This code is from a different tailor. It only works on orders with them.";
    public const string NothingOff = "This voucher can't be used on this order.";
}

/// <summary>
/// How much a voucher takes off one checkout. It is never more than the payer earns on the order: TailorFit's fee
/// (commission on the garment before tax, plus the service fee) for its own codes, the tailor's share for theirs. So
/// escrow always still holds everyone else's money, the delivery fees and the refundable buffer.
/// </summary>
public static class VoucherDiscount
{
    /// <summary>₦100: something is always left to pay, because an order starts with a verified payment.</summary>
    public const long MinPayableMinor = 100_00;

    public static long Calculate(Voucher voucher, CheckoutTotals totals, int tailorShareBps)
    {
        var garment = totals.Lines.Single(l => l.Kind == ChargeKind.Garment);
        var service = totals.Lines.SingleOrDefault(l => l.Kind == ChargeKind.ServiceFee);
        var garmentNet = garment.AmountMinor - garment.TaxMinor;
        var tailorShare = CheckoutCalculator.Percent(garmentNet, tailorShareBps);
        var platformFee = garmentNet - tailorShare + (service is null ? 0 : service.AmountMinor - service.TaxMinor);
        var most = Math.Min(voucher.TailorUserId is null ? platformFee : tailorShare, totals.TotalMinor - MinPayableMinor);
        return Math.Clamp(voucher.ValueOn(garment.AmountMinor), 0, Math.Max(0, most));
    }
}

/// <summary>
/// One voucher used on an order. Each use takes a numbered slot (1, 2, ...) per customer, and a unique index on the slot
/// stops two checkouts at the same moment from going past the customer's limit. Released when the order is cancelled.
/// </summary>
public sealed class VoucherUse
{
    private VoucherUse() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string VoucherId { get; private set; } = string.Empty;
    public string OrderId { get; private set; } = string.Empty;
    public string CustomerUserId { get; private set; } = string.Empty;
    public int Slot { get; private set; }
    public long DiscountMinor { get; private set; }
    public DateTimeOffset UsedAtUtc { get; private set; }
    public DateTimeOffset? ReleasedAtUtc { get; private set; }

    public static VoucherUse Create(string voucherId, string orderId, string customerUserId, int slot, long discountMinor, DateTimeOffset now) => new()
    {
        VoucherId = voucherId,
        OrderId = orderId,
        CustomerUserId = customerUserId,
        Slot = slot,
        DiscountMinor = discountMinor,
        UsedAtUtc = now
    };

    public void Release(DateTimeOffset now) => ReleasedAtUtc ??= now;
}

/// <summary>A code a customer typed in and kept, so the app offers it at checkout.</summary>
public sealed class SavedVoucher
{
    private SavedVoucher() { }

    public string VoucherId { get; private set; } = string.Empty;
    public string CustomerUserId { get; private set; } = string.Empty;
    public DateTimeOffset SavedAtUtc { get; private set; }

    public static SavedVoucher Create(string voucherId, string customerUserId, DateTimeOffset now) =>
        new() { VoucherId = voucherId, CustomerUserId = customerUserId, SavedAtUtc = now };
}
