using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Infrastructure.Persistence;

internal sealed class DesignReviewConfiguration : IEntityTypeConfiguration<DesignReview>
{
    public void Configure(EntityTypeBuilder<DesignReview> builder)
    {
        builder.ToTable("DesignReviews");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => r.OrderId).IsUnique();
        builder.HasIndex(r => new { r.DesignId, r.Status, r.CreatedAtUtc });
        builder.HasIndex(r => r.CustomerUserId);
        builder.Property(r => r.Condition).HasConversion<string>().HasMaxLength(24);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(r => r.Comment).HasMaxLength(DesignReview.MaxCommentLength);
        builder.Property(r => r.AdminModerationNote).HasMaxLength(DesignReview.MaxModerationNoteLength);
        builder.HasMany(r => r.Photos)
            .WithOne()
            .HasForeignKey(p => p.ReviewId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Photos).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Every change touches UpdatedAtUtc, so this also serialises the photo limit.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class DesignReviewPhotoConfiguration : IEntityTypeConfiguration<DesignReviewPhoto>
{
    public void Configure(EntityTypeBuilder<DesignReviewPhoto> builder)
    {
        builder.ToTable("DesignReviewPhotos");
        builder.HasKey(p => p.Id);
        builder.HasIndex(p => p.ReviewId);
        builder.Property(p => p.ObjectKey).HasMaxLength(256);
        builder.Property(p => p.ContentType).HasMaxLength(64);
    }
}

internal sealed class DesignReviewRepository(TailorFitDbContext db) : IDesignReviewRepository
{
    private DbSet<DesignReview> Reviews => db.Set<DesignReview>();

    public Task<DesignReview?> FindByIdAsync(string reviewId, CancellationToken ct = default) =>
        Reviews.Include(r => r.Photos).FirstOrDefaultAsync(r => r.Id == reviewId, ct);

    public Task<DesignReview?> FindByOrderAsync(string orderId, CancellationToken ct = default) =>
        Reviews.Include(r => r.Photos).FirstOrDefaultAsync(r => r.OrderId == orderId, ct);

    public async Task<(IReadOnlyList<DesignReview> Items, int Total, int PublishedCount, int PublishedTotalStars)>
        ListPublishedForDesignAsync(string designId, PageRequest page, CancellationToken ct = default)
    {
        var query = Reviews.AsNoTracking()
            .Include(r => r.Photos)
            .Where(r => r.DesignId == designId && r.Status == ReviewStatus.Published);

        var total = await query.CountAsync(ct);
        var totalStars = total == 0 ? 0 : await query.SumAsync(r => r.Rating, ct);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenByDescending(r => r.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);

        return (items, total, total, totalStars);
    }

    public async Task<(int Count, int TotalStars)> GetPublishedAggregateForDesignAsync(string designId, CancellationToken ct = default)
    {
        var query = Reviews.AsNoTracking()
            .Where(r => r.DesignId == designId && r.Status == ReviewStatus.Published);
        var count = await query.CountAsync(ct);
        if (count == 0) return (0, 0);
        var totalStars = await query.SumAsync(r => r.Rating, ct);
        return (count, totalStars);
    }

    public async Task<(IReadOnlyList<(DesignReview Review, string OrderTitle)> Items, int Total)> SearchAdminAsync(
        ReviewStatus? status,
        ReviewCondition? condition,
        int? maxRating,
        string? designId,
        string? search,
        IReadOnlyCollection<string>? matchingCustomerIds,
        PageRequest page,
        CancellationToken ct = default)
    {
        var query =
            from r in Reviews.AsNoTracking().Include(x => x.Photos)
            join o in db.Set<Order>().AsNoTracking() on r.OrderId equals o.Id
            select new { Review = r, OrderTitle = o.Title };

        if (status is not null) query = query.Where(x => x.Review.Status == status.Value);
        if (condition is not null) query = query.Where(x => x.Review.Condition == condition.Value);
        if (maxRating is not null) query = query.Where(x => x.Review.Rating <= maxRating.Value);
        if (designId is not null) query = query.Where(x => x.Review.DesignId == designId);

        if (search is not null)
        {
            var term = search.ToLowerInvariant();
            var userIds = matchingCustomerIds ?? [];
            query = query.Where(x =>
                x.Review.OrderId.ToLower().Contains(term)
                || x.OrderTitle.ToLower().Contains(term)
                || (x.Review.Comment != null && x.Review.Comment.ToLower().Contains(term))
                || userIds.Contains(x.Review.CustomerUserId));
        }

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(x => x.Review.CreatedAtUtc)
            .ThenByDescending(x => x.Review.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);

        return (rows.Select(x => (x.Review, x.OrderTitle)).ToList(), total);
    }

    public void Add(DesignReview review) => Reviews.Add(review);

    public void Remove(DesignReview review) => Reviews.Remove(review);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
