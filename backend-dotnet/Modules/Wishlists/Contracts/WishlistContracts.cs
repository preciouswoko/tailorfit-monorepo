namespace TailorFit.Modules.Wishlists.Contracts;

public record AddWishlistItemRequest(string? DesignId);

/// <summary>
/// Status is NeedsDetails, WaitingForTailor, ReadyToPay, Gifted, Paid or Unavailable. <paramref name="PriceMinor"/> is the
/// design's price; <paramref name="AmountToPayMinor"/> is the order's full total (delivery and fees included), set only
/// when ReadyToPay; <paramref name="GiftAmountMinor"/> is the design price a well-wisher can gift immediately while
/// NeedsDetails or WaitingForTailor. <paramref name="GiftedByName"/> and <paramref name="GiftedAmountMinor"/> are set
/// only for the customer's own list when Gifted. <paramref name="OrderId"/> is the order placed for this item, if any.
/// </summary>
public record WishlistItemResponse(
    string DesignId, string Title, string? TailorBusinessName, string? CoverPhotoUrl, long? PriceMinor, string Currency,
    string Status, long? AmountToPayMinor, string? OrderId, DateTimeOffset AddedAtUtc,
    long? GiftAmountMinor = null, string? GiftedByName = null, long? GiftedAmountMinor = null);

/// <summary>The customer's own list. <paramref name="ShareUrl"/> is null while the list is private.</summary>
public record WishlistResponse(IReadOnlyList<WishlistItemResponse> Items, string? ShareUrl);

/// <summary>One item as anyone with the link sees it: never the order, address, measurements or who paid.</summary>
public record SharedWishlistItemResponse(
    string DesignId, string Title, string? TailorBusinessName, string? CoverPhotoUrl, long? PriceMinor, string Currency,
    string Status, long? AmountToPayMinor, long? GiftAmountMinor = null);

/// <summary>A shared list. Only the owner's first name is shown.</summary>
public record SharedWishlistResponse(string OwnerFirstName, IReadOnlyList<SharedWishlistItemResponse> Items);

/// <summary>The payer's name is shown to the owner; the email gets the payment provider's receipt.</summary>
public record PayWishlistItemRequest(string? PayerName, string? PayerEmail);

public record WishlistCheckoutResponse(string Reference, string AuthorizationUrl, long AmountMinor, string Currency);

/// <summary>Status is Pending, Succeeded or Failed.</summary>
public record WishlistPaymentResponse(string Reference, string Status, long AmountMinor, string Currency);
