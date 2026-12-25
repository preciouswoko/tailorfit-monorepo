using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Wishlists.Contracts;
using TailorFit.Modules.Wishlists.Domain;

namespace TailorFit.Modules.Wishlists.Application;

internal static class WishlistMessages
{
    public const string ChangedConcurrently = "Your wishlist was changed by another request. Try again.";
}

/// <summary>Builds the owner's view of their list.</summary>
public sealed class WishlistMapper(WishlistItems items, WishlistShareOptions share)
{
    public async Task<WishlistResponse> ToResponseAsync(Wishlist wishlist, CancellationToken ct = default) => new(
        await items.ListAsync(wishlist, ct),
        wishlist.ShareToken is { } token && share.IsConfigured ? share.LinkFor(token) : null);
}

public sealed class GetMyWishlist(IWishlistRepository wishlists, WishlistMapper mapper)
{
    public async Task<WishlistResponse> HandleAsync(string customerUserId, CancellationToken ct = default)
    {
        var wishlist = await wishlists.FindForCustomerAsync(customerUserId, ct);
        return wishlist is null ? new WishlistResponse([], null) : await mapper.ToResponseAsync(wishlist, ct);
    }
}

/// <summary>Saves a design the customer can see in the marketplace. Saving it twice changes nothing.</summary>
public sealed class AddWishlistItem(
    IWishlistRepository wishlists, IDesignCatalogue catalogue, WishlistMapper mapper, TimeProvider clock)
{
    public async Task<Result<WishlistResponse>> HandleAsync(string customerUserId, AddWishlistItemRequest request, CancellationToken ct = default)
    {
        var designId = request.DesignId?.Trim();
        if (string.IsNullOrEmpty(designId) || designId.Length > Wishlist.MaxDesignIdLength) return Error.Validation("designId is required.");
        if ((await catalogue.ListCardsAsync([designId], ct)).Count == 0) return Error.NotFound("This design is no longer available.");

        var now = clock.GetUtcNow();
        var wishlist = await wishlists.FindForCustomerAsync(customerUserId, ct);
        if (wishlist is null)
        {
            wishlist = Wishlist.Create(customerUserId, now);
            wishlists.Add(wishlist);
        }

        var problem = wishlist.Add(designId, now);
        if (problem is not null) return Error.Conflict(problem);
        if (!await wishlists.TrySaveChangesAsync(ct)) return Error.Conflict(WishlistMessages.ChangedConcurrently);
        return await mapper.ToResponseAsync(wishlist, ct);
    }
}

/// <summary>Takes a design off the list. Refuses while an unclaimed gift is active so money isn't forgotten.</summary>
public sealed class RemoveWishlistItem(IWishlistRepository wishlists, IWishlistGifts? gifts = null)
{
    public async Task<Result<bool>> HandleAsync(string customerUserId, string designId, CancellationToken ct = default)
    {
        if (gifts is not null && await gifts.FindFundedAsync(customerUserId, designId, ct) is not null)
            return Error.Conflict("Return or claim this gift before removing the item from your wishlist.");
        var wishlist = await wishlists.FindForCustomerAsync(customerUserId, ct);
        if (wishlist is null) return true;
        wishlist.Remove(designId);
        return await wishlists.TrySaveChangesAsync(ct) ? true : Error.Conflict(WishlistMessages.ChangedConcurrently);
    }
}

/// <summary>Customer returns an unclaimed wishlist gift so the well-wisher gets an automatic refund.</summary>
public sealed class ReturnWishlistGift(IWishlistGifts gifts)
{
    public Task<Result<bool>> HandleAsync(string customerUserId, string designId, CancellationToken ct = default) =>
        gifts.ReturnToPayerAsync(customerUserId, designId, ct);
}

public sealed class ShareWishlist(IWishlistRepository wishlists, WishlistMapper mapper, WishlistShareOptions share)
{
    public async Task<Result<WishlistResponse>> HandleAsync(string customerUserId, CancellationToken ct = default)
    {
        if (!share.IsConfigured) return Error.Unavailable("Sharing isn't available right now.");
        var wishlist = await wishlists.FindForCustomerAsync(customerUserId, ct);
        if (wishlist is null || wishlist.Items.Count == 0) return Error.Conflict("Save a design to your wishlist before sharing it.");

        wishlist.Share();
        if (!await wishlists.TrySaveChangesAsync(ct)) return Error.Conflict(WishlistMessages.ChangedConcurrently);
        return await mapper.ToResponseAsync(wishlist, ct);
    }
}

public sealed class StopSharingWishlist(IWishlistRepository wishlists)
{
    public async Task<Result<bool>> HandleAsync(string customerUserId, CancellationToken ct = default)
    {
        var wishlist = await wishlists.FindForCustomerAsync(customerUserId, ct);
        if (wishlist is null) return true;
        wishlist.StopSharing();
        return await wishlists.TrySaveChangesAsync(ct) ? true : Error.Conflict(WishlistMessages.ChangedConcurrently);
    }
}
