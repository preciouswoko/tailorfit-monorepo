using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Payments.Contracts;

/// <summary>A well-wisher pays upfront for a design on a customer's shared wishlist before checkout is complete.</summary>
public record StartWishlistGiftRequest(
    string CustomerUserId,
    string DesignId,
    string DesignTitle,
    long AmountMinor,
    string Currency,
    string? PayerName,
    string? PayerEmail,
    string ReturnUrl);

/// <summary>An active funded gift waiting to be applied to the customer's order for a design.</summary>
public record WishlistGiftSummary(
    string GiftId,
    string DesignId,
    long AmountMinor,
    string Currency,
    string PayerName,
    DateTimeOffset FundedAtUtc,
    DateTimeOffset? ExpiresAtUtc);

/// <summary>
/// Manages upfront wishlist gifts paid by well-wishers without an account. Funds are held safely in a gift ledger
/// account until automatically applied to the customer's accepted order or refunded back to the well-wisher.
/// </summary>
public interface IWishlistGifts
{
    Task<Result<PaymentCheckoutResponse>> StartAsync(StartWishlistGiftRequest request, CancellationToken ct = default);

    /// <summary>Checks a gift payment status for this customer; confirms Pending gifts with the provider first.</summary>
    Task<Result<GuestPaymentStatus>> GetStatusAsync(string customerUserId, string reference, CancellationToken ct = default);

    /// <summary>Funded gifts currently waiting for this customer across the given designs.</summary>
    Task<IReadOnlyList<WishlistGiftSummary>> ListFundedAsync(
        string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default);

    /// <summary>Funded gift currently waiting for this customer on one design, if any.</summary>
    Task<WishlistGiftSummary?> FindFundedAsync(string customerUserId, string designId, CancellationToken ct = default);

    /// <summary>Customer chooses to decline/return an unclaimed gift so the well-wisher gets an automatic refund.</summary>
    Task<Result<bool>> ReturnToPayerAsync(string customerUserId, string designId, CancellationToken ct = default);
}
