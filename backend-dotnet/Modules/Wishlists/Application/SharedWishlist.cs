using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Wishlists.Contracts;
using TailorFit.Modules.Wishlists.Domain;

namespace TailorFit.Modules.Wishlists.Application;

/// <summary>What anyone with the link sees. A wrong or turned-off link is simply not found.</summary>
public sealed class GetSharedWishlist(IWishlistRepository wishlists, WishlistItems items, IUserDirectory users)
{
    private const string FallbackName = "Your friend";

    public async Task<Result<SharedWishlistResponse>> HandleAsync(string shareToken, CancellationToken ct = default)
    {
        var wishlist = await wishlists.FindByShareTokenAsync(shareToken, ct);
        if (wishlist is null) return Error.NotFound();

        var owner = await users.GetContactAsync(wishlist.CustomerUserId, ct);
        var firstName = owner?.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        return new SharedWishlistResponse(
            firstName ?? FallbackName,
            (await items.ListAsync(wishlist, ct))
                .Where(i => i.Status != nameof(WishlistItemStatus.Unavailable))
                .Select(i => new SharedWishlistItemResponse(
                    i.DesignId, i.Title, i.TailorBusinessName, i.CoverPhotoUrl, i.PriceMinor, i.Currency, i.Status, i.AmountToPayMinor))
                .ToList());
    }
}

/// <summary>
/// Someone with the link pays for one item. The amount comes from the customer's order, never from the caller, and the
/// money goes through the order's normal escrow and refunds.
/// </summary>
public sealed class PayForSharedItem(
    IWishlistRepository wishlists, WishlistItems items, IGuestOrderPayments payments, WishlistShareOptions share)
{
    public async Task<Result<WishlistCheckoutResponse>> HandleAsync(
        string shareToken, string designId, PayWishlistItemRequest request, CancellationToken ct = default)
    {
        if (!share.IsConfigured) return Error.Unavailable("Payments are not available right now.");
        var wishlist = await wishlists.FindByShareTokenAsync(shareToken, ct);
        var item = wishlist is null ? null : (await items.ListAsync(wishlist, ct)).FirstOrDefault(i => i.DesignId == designId);
        if (item is null) return Error.NotFound();
        if (item.Status == nameof(WishlistItemStatus.Paid)) return Error.Conflict("Someone has already paid for this.");
        if (item.Status != nameof(WishlistItemStatus.ReadyToPay)) return Error.Conflict("This item isn't ready to be paid for yet.");

        var started = await payments.StartAsync(
            new GuestPaymentRequest(wishlist!.CustomerUserId, item.OrderId!, request.PayerName, request.PayerEmail, share.LinkFor(shareToken)), ct);
        return started.IsSuccess
            ? new WishlistCheckoutResponse(
                started.Value!.Reference, started.Value.AuthorizationUrl, started.Value.AmountMinor, started.Value.Currency)
            : started.Error!;
    }
}

/// <summary>The payer comes back from checkout and sees whether it worked.</summary>
public sealed class GetSharedItemPayment(IWishlistRepository wishlists, IGuestOrderPayments payments)
{
    public async Task<Result<WishlistPaymentResponse>> HandleAsync(string shareToken, string reference, CancellationToken ct = default)
    {
        var wishlist = await wishlists.FindByShareTokenAsync(shareToken, ct);
        if (wishlist is null) return Error.NotFound();
        var payment = await payments.GetStatusAsync(wishlist.CustomerUserId, reference, ct);
        return payment.IsSuccess
            ? new WishlistPaymentResponse(
                payment.Value!.Reference, payment.Value.Status, payment.Value.AmountMinor, payment.Value.Currency)
            : payment.Error!;
    }
}
