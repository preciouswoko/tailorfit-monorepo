using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Pricing.Contracts;

/// <summary>
/// The voucher a quote used. The discount is tax-inclusive with its tax beside it, both positive. TailorFit pays for its
/// own codes out of its fee; with <paramref name="PaidByTailor"/> it comes out of the tailor's share instead.
/// </summary>
public record AppliedVoucher(string VoucherId, string Code, long DiscountMinor, long DiscountTaxMinor, bool PaidByTailor);

/// <summary>
/// Vouchers at checkout. Staging marks the voucher a quote used as used, in the caller's unit of work, so it is saved
/// with the order or not at all; a clash with another checkout makes that save fail. Cancelling an order gives the
/// voucher back.
/// </summary>
public interface IVouchers
{
    Task<Result<bool>> StageAsync(string customerUserId, string orderId, AppliedVoucher applied, CancellationToken ct = default);

    Task ReleaseAsync(string orderId, CancellationToken ct = default);
}

/// <summary>A code the customer was given.</summary>
public record SaveVoucherRequest(string? Code);

/// <summary>
/// A voucher the customer can use now. Kind is Percent (percentBps of the garment price, at most maxDiscountMinor) or
/// Amount (amountMinor off). MinOrderMinor is the lowest garment price it works on. TailorId and TailorName are set when
/// it only works on orders with that tailor.
/// </summary>
public record MyVoucherResponse(
    string VoucherId, string Code, string Description, string Kind, int? PercentBps, long? AmountMinor, long? MaxDiscountMinor,
    long MinOrderMinor, string Currency, DateTimeOffset? ExpiresAtUtc, int UsesLeft,
    string? TailorId, string? TailorName);

/// <summary>
/// A new voucher. Give percentBps for Percent or amountMinor for Amount. Leave startsAtUtc out for now, expiresAtUtc for
/// no end, maxUses for no overall limit; maxUsesPerCustomer is 1 by default. Listed shows it to every customer.
/// </summary>
public record CreateVoucherRequest(
    string? Code, string? Description, string? Kind, int? PercentBps, long? AmountMinor, long? MaxDiscountMinor, long? MinOrderMinor,
    DateTimeOffset? StartsAtUtc, DateTimeOffset? ExpiresAtUtc, int? MaxUses, int? MaxUsesPerCustomer, bool Listed, string? Reason);

public record StopVoucherRequest(string? Reason);

/// <summary>A tailor's new code, for orders with them. The same rules as <see cref="CreateVoucherRequest"/>.</summary>
public record CreateTailorVoucherRequest(
    string? Code, string? Description, string? Kind, int? PercentBps, long? AmountMinor, long? MaxDiscountMinor, long? MinOrderMinor,
    DateTimeOffset? ExpiresAtUtc, int? MaxUses, int? MaxUsesPerCustomer, bool Listed);

/// <summary>A tailor's own code. State is Active, Ended (expired or fully used) or Stopped.</summary>
public record TailorVoucherResponse(
    string VoucherId, string Code, string Description, string Kind, int? PercentBps, long? AmountMinor, long? MaxDiscountMinor,
    long MinOrderMinor, string Currency, DateTimeOffset? ExpiresAtUtc, int? MaxUses, int MaxUsesPerCustomer, bool Listed, int Uses,
    long DiscountGivenMinor, DateTimeOffset CreatedAtUtc, string State);

/// <summary>A voucher as admins see it; tailorId is set on a tailor's own code. Uses and discountGivenMinor leave out cancelled orders.</summary>
public record VoucherResponse(
    string VoucherId, string Code, string Description, string Kind, int? PercentBps, long? AmountMinor, long? MaxDiscountMinor,
    long MinOrderMinor, string Currency, DateTimeOffset StartsAtUtc, DateTimeOffset? ExpiresAtUtc, int? MaxUses, int MaxUsesPerCustomer,
    bool Listed, int Uses, long DiscountGivenMinor, string Reason, string CreatedByUserId, DateTimeOffset CreatedAtUtc,
    DateTimeOffset? StoppedAtUtc, string? StoppedByUserId, string? StopReason, string? TailorId, string? TailorUserId);
