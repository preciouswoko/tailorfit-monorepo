using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Wishlists.Contracts;
using TailorFit.Modules.Wishlists.Domain;

namespace TailorFit.Modules.Wishlists.Application;

/// <summary>
/// Reads each item's design and order. An item's order is the customer's newest order for that design that is still
/// unpaid or was placed after the item was saved, so ordering from anywhere in the app moves the item along, and an
/// old finished order doesn't mark a newly saved design as paid.
/// </summary>
public sealed class WishlistItems(IDesignCatalogue catalogue, ICustomerDesignOrders orders, IObjectStorage storage)
{
    private const int PhotoLinkMinutes = 60;
    private const string RemovedDesignTitle = "Design no longer available";
    private const string DefaultCurrency = "NGN";

    /// <summary>The items, newest first.</summary>
    public async Task<IReadOnlyList<WishlistItemResponse>> ListAsync(Wishlist wishlist, CancellationToken ct = default)
    {
        if (wishlist.Items.Count == 0) return [];
        var designIds = wishlist.Items.Select(i => i.DesignId).ToList();
        var cards = (await catalogue.ListCardsAsync(designIds, ct)).ToDictionary(c => c.DesignId, StringComparer.Ordinal);
        var ordersByDesign = (await orders.ListAsync(wishlist.CustomerUserId, designIds, ct)).ToLookup(o => o.DesignId, StringComparer.Ordinal);

        return wishlist.Items
            .OrderByDescending(i => i.AddedAtUtc)
            .Select(i => ToResponse(i, cards.GetValueOrDefault(i.DesignId), OrderFor(i, ordersByDesign[i.DesignId])))
            .ToList();
    }

    private static CustomerDesignOrder? OrderFor(WishlistItem item, IEnumerable<CustomerDesignOrder> newestFirst) =>
        newestFirst.FirstOrDefault(o => !o.IsPaid || o.PlacedAtUtc >= item.AddedAtUtc);

    private WishlistItemResponse ToResponse(WishlistItem item, DesignCard? card, CustomerDesignOrder? order)
    {
        var status = StatusOf(card, order);
        return new WishlistItemResponse(
            item.DesignId,
            order?.Title ?? card?.Title ?? RemovedDesignTitle,
            card?.TailorBusinessName,
            card?.CoverPhotoObjectKey is { } key && storage.IsConfigured ? storage.CreatePresignedGetUrl(key, PhotoLinkMinutes) : null,
            card?.PriceMinor,
            order?.Currency ?? card?.Currency ?? DefaultCurrency,
            status.ToString(),
            status == WishlistItemStatus.ReadyToPay ? order!.TotalMinor : null,
            order?.OrderId,
            item.AddedAtUtc);
    }

    private static WishlistItemStatus StatusOf(DesignCard? card, CustomerDesignOrder? order) => order switch
    {
        { IsPaid: true } => WishlistItemStatus.Paid,
        { Status: "Accepted", TotalMinor: > 0 } => WishlistItemStatus.ReadyToPay,
        not null => WishlistItemStatus.WaitingForTailor,
        null => card is { IsOrderable: true } ? WishlistItemStatus.NeedsDetails : WishlistItemStatus.Unavailable
    };
}
