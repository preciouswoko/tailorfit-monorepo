using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Orders.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b). An order still in progress, as customer or tailor, blocks deletion. Orders are transaction
/// records and stay, but a customer's street addresses, phone numbers, pins and notes go; their custom requests are
/// closed and lose the description and photos. Their reviews go too, and those designs' ratings are worked out again.
/// </summary>
internal sealed class OrdersAccountErasure(
    TailorFitDbContext db, IObjectStorage storage, IDesignReviewRepository reviews, IDesignCatalogue catalogue) : IAccountErasure
{
    public async Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default)
    {
        var open = await db.Set<Order>().AsNoTracking()
            .CountAsync(o => (o.CustomerUserId == userId || o.TailorUserId == userId)
                && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled, ct);
        return open == 0
            ? []
            : [new(AccountDeletionBlockerCodes.OpenOrders,
                open == 1
                    ? "You have an order in progress. Wait until it is completed or cancelled."
                    : $"You have {open} orders in progress. Wait until they are completed or cancelled.")];
    }

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var orders = await db.Set<Order>().Where(o => o.CustomerUserId == userId).ToListAsync(ct);
        foreach (var order in orders) order.ErasePersonalDetails();

        var requests = await db.Set<CustomRequest>()
            .Include(r => r.Photos)
            .Include(r => r.Quotes)
            .Where(r => r.CustomerUserId == userId)
            .ToListAsync(ct);
        var removedPhotos = requests.SelectMany(r => r.ErasePersonalDetails(now)).ToList();
        var reviewPhotos = new List<string>();
        var userReviews = await db.Set<DesignReview>()
            .Include(r => r.Photos)
            .Where(r => r.CustomerUserId == userId)
            .ToListAsync(ct);
        foreach (var rev in userReviews)
            reviewPhotos.AddRange(rev.Photos.Select(p => p.ObjectKey));
        if (userReviews.Count > 0)
            db.Set<DesignReview>().RemoveRange(userReviews);

        var allPhotoKeys = removedPhotos.Select(p => p.ObjectKey).Concat(reviewPhotos).ToList();
        if (allPhotoKeys.Count > 0 && storage.IsConfigured)
            await storage.DeleteObjectsAsync(allPhotoKeys, ct);

        // One transaction: once the reviews are gone, a retry could no longer tell which ratings to work out again.
        var ratedDesignIds = userReviews.Select(r => r.DesignId).OfType<string>().Distinct().ToList();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.SaveChangesAsync(ct);
        foreach (var designId in ratedDesignIds)
        {
            var (count, totalStars) = await reviews.GetPublishedAggregateForDesignAsync(designId, ct);
            await catalogue.SetRatingAggregateAsync(designId, count, totalStars, ct);
        }
        await transaction.CommitAsync(ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
