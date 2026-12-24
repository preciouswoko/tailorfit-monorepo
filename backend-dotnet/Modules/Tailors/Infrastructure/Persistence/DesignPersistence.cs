using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Infrastructure.Persistence;

internal sealed class DesignConfiguration : IEntityTypeConfiguration<Design>
{
    public void Configure(EntityTypeBuilder<Design> builder)
    {
        builder.ToTable("Designs");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Id).HasMaxLength(16);
        builder.Property(d => d.TailorProfileId).HasMaxLength(16);
        builder.Property(d => d.Title).HasMaxLength(Design.MaxTitleLength);
        builder.Property(d => d.Description).HasMaxLength(Design.MaxDescriptionLength);
        builder.Property(d => d.Category).HasConversion<string>().HasMaxLength(24);
        builder.Property(d => d.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(d => d.VideoObjectKey).HasMaxLength(200);
        builder.Property(d => d.VideoContentType).HasMaxLength(32);
        builder.Ignore(d => d.CanAddPhoto);
        builder.Ignore(d => d.HasVideo);

        builder.HasIndex(d => new { d.TailorProfileId, d.Status });
        builder.HasIndex(d => new { d.Status, d.Category, d.PublishedAtUtc });
        builder.HasIndex(d => new { d.Status, d.CompletedOrders });

        builder.HasOne<TailorProfile>().WithMany().HasForeignKey(d => d.TailorProfileId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(d => d.Photos).WithOne().HasForeignKey(p => p.DesignId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(d => d.Photos).UsePropertyAccessMode(PropertyAccessMode.Field);

        // Every change touches UpdatedAtUtc, so this also serialises the photo limit.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class DesignPhotoConfiguration : IEntityTypeConfiguration<DesignPhoto>
{
    public void Configure(EntityTypeBuilder<DesignPhoto> builder)
    {
        builder.ToTable("DesignPhotos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(16);
        builder.Property(p => p.DesignId).HasMaxLength(16);
        builder.Property(p => p.ObjectKey).HasMaxLength(200);
        builder.Property(p => p.ContentType).HasMaxLength(32);
    }
}

internal sealed class DesignRepository(TailorFitDbContext db) : IDesignRepository
{
    private DbSet<Design> Designs => db.Set<Design>();

    public Task<Design?> FindOwnAsync(string tailorProfileId, string designId, CancellationToken ct = default) =>
        Designs.Include(d => d.Photos)
            .FirstOrDefaultAsync(d => d.Id == designId && d.TailorProfileId == tailorProfileId && d.Status != DesignStatus.Archived, ct);

    public async Task<(IReadOnlyList<Design> Items, int Total)> ListOwnAsync(
        string tailorProfileId, DesignStatus? status, PageRequest page, CancellationToken ct = default)
    {
        var query = Designs.AsNoTracking().Where(d => d.TailorProfileId == tailorProfileId && d.Status != DesignStatus.Archived);
        if (status is { } s) query = query.Where(d => d.Status == s);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(d => d.CreatedAtUtc).ThenBy(d => d.Id)
            .Skip(page.Skip).Take(page.PageSize).Include(d => d.Photos).AsSplitQuery().ToListAsync(ct);
        return (items, total);
    }

    public Task<int> CountActiveAsync(string tailorProfileId, CancellationToken ct = default) =>
        Designs.CountAsync(d => d.TailorProfileId == tailorProfileId && d.Status != DesignStatus.Archived, ct);

    public async Task<(IReadOnlyList<DesignListing> Items, int Total)> SearchPublicAsync(DesignQuery q, CancellationToken ct = default)
    {
        var profiles = VerifiedProfiles;
        if (q.City is not null) profiles = profiles.Where(p => p.City.ToLower() == q.City.ToLower());
        if (q.CountryCode is not null) profiles = profiles.Where(p => p.CountryCode == q.CountryCode);

        var query = Published.Where(d => profiles.Any(p => p.Id == d.TailorProfileId));
        if (!q.IncludeUnavailable) query = query.Where(d => d.IsAvailable);
        if (q.TailorId is not null) query = query.Where(d => d.TailorProfileId == q.TailorId);
        if (q.Category is { } category) query = query.Where(d => d.Category == category);
        if (q.MinPrice is { } min) query = query.Where(d => d.PriceMinor >= min);
        if (q.MaxPrice is { } max) query = query.Where(d => d.PriceMinor <= max);
        if (q.MaxTurnaroundDays is { } days) query = query.Where(d => d.TurnaroundDays <= days);
        if (q.Search is not null)
        {
            var pattern = $"%{q.Search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            query = query.Where(d => EF.Functions.ILike(d.Title, pattern)
                || (d.Description != null && EF.Functions.ILike(d.Description, pattern))
                || profiles.Any(p => p.Id == d.TailorProfileId && EF.Functions.ILike(p.BusinessName, pattern)));
        }

        var total = await query.CountAsync(ct);
        var ordered = q.Sort switch
        {
            DesignSort.PriceLow => query.OrderBy(d => d.PriceMinor).ThenByDescending(d => d.PublishedAtUtc),
            DesignSort.PriceHigh => query.OrderByDescending(d => d.PriceMinor).ThenByDescending(d => d.PublishedAtUtc),
            DesignSort.BestSelling => query.OrderByDescending(d => d.CompletedOrders)
                .ThenByDescending(d => d.AverageRating ?? 0)
                .ThenByDescending(d => d.PublishedAtUtc),
            _ => query.OrderByDescending(d => d.PublishedAtUtc)
        };

        var page = await ordered.ThenBy(d => d.Id).Skip(q.Page.Skip).Take(q.Page.PageSize)
            .Include(d => d.Photos).AsSplitQuery().ToListAsync(ct);
        return (await WithTailorsAsync(page, ct), total);
    }

    public async Task<DesignListing?> FindPublicAsync(string designId, CancellationToken ct = default)
    {
        var profiles = VerifiedProfiles;
        var design = await Published.Where(d => d.Id == designId && profiles.Any(p => p.Id == d.TailorProfileId))
            .Include(d => d.Photos).FirstOrDefaultAsync(ct);
        return design is null ? null : (await WithTailorsAsync([design], ct)).Single();
    }

    public void Add(Design design) => Designs.Add(design);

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

    private IQueryable<Design> Published => Designs.AsNoTracking().Where(d => d.Status == DesignStatus.Published);

    private IQueryable<TailorProfile> VerifiedProfiles =>
        db.Set<TailorProfile>().AsNoTracking().Where(p => p.Status == VerificationStatus.Verified);

    /// <summary>Adds the tailor fields cards show, in one query for the page.</summary>
    private async Task<IReadOnlyList<DesignListing>> WithTailorsAsync(IReadOnlyList<Design> designs, CancellationToken ct)
    {
        var ids = designs.Select(d => d.TailorProfileId).Distinct().ToList();
        var tailors = await db.Set<TailorProfile>().AsNoTracking().Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.BusinessName, p.City, p.CountryCode })
            .ToDictionaryAsync(p => p.Id, ct);
        return designs.Select(d =>
        {
            var t = tailors[d.TailorProfileId];
            var photos = d.Photos.OrderBy(p => p.CreatedAtUtc).Select(p => new DesignPhotoRef(p.Id, p.ObjectKey)).ToList();
            return new DesignListing(d, t.BusinessName, t.City, t.CountryCode, photos);
        }).ToList();
    }
}

/// <summary>Read and counter access for orders and reviews. Counters change atomically in SQL, so concurrent orders never lose a count.</summary>
internal sealed class DesignCatalogue(TailorFitDbContext db, TailorBlacklistScreen screen) : IDesignCatalogue
{
    /// <summary>Also null when the tailor is blacklisted (T41): customers can't place new orders with them.</summary>
    public async Task<OrderableDesign?> FindOrderableAsync(string designId, CancellationToken ct = default)
    {
        var found = await (
            from d in db.Set<Design>().AsNoTracking()
            join p in db.Set<TailorProfile>().AsNoTracking() on d.TailorProfileId equals p.Id
            where d.Id == designId && d.Status == DesignStatus.Published && d.IsAvailable && p.Status == VerificationStatus.Verified
            select new
            {
                Design = new OrderableDesign(d.Id, p.Id, p.UserId, d.Title, d.Category.ToString(), d.PriceMinor, Design.Currency, d.TurnaroundDays,
                    p.Latitude, p.Longitude, p.City, p.CountryCode),
                p.BusinessPhone
            })
            .FirstOrDefaultAsync(ct);
        if (found is null) return null;

        var blocked = await screen.BlockedAsync([new TailorToScreen(found.Design.TailorUserId, found.BusinessPhone)], ct);
        return blocked.Count == 0 ? found.Design : null;
    }

    public async Task<IReadOnlyList<DesignCard>> ListCardsAsync(IReadOnlyCollection<string> designIds, CancellationToken ct = default)
    {
        var found = await (
            from d in db.Set<Design>().AsNoTracking()
            join p in db.Set<TailorProfile>().AsNoTracking() on d.TailorProfileId equals p.Id
            where designIds.Contains(d.Id) && d.Status == DesignStatus.Published && p.Status == VerificationStatus.Verified
            select new
            {
                Card = new DesignCard(d.Id, p.Id, p.BusinessName, d.Title, d.PriceMinor, Design.Currency, d.IsAvailable,
                    d.Photos.OrderBy(ph => ph.CreatedAtUtc).Select(ph => ph.ObjectKey).FirstOrDefault()),
                p.UserId,
                p.BusinessPhone
            })
            .ToListAsync(ct);

        var blocked = await screen.BlockedAsync(found.Select(f => new TailorToScreen(f.UserId, f.BusinessPhone)).ToList(), ct);
        return found.Select(f => blocked.Contains(f.UserId) ? f.Card with { IsOrderable = false } : f.Card).ToList();
    }

    public async Task<IReadOnlyList<string>> ListPhotoKeysAsync(string designId, CancellationToken ct = default) =>
        await db.Set<Design>().AsNoTracking()
            .Where(d => d.Id == designId)
            .SelectMany(d => d.Photos)
            .OrderBy(p => p.CreatedAtUtc)
            .Select(p => p.ObjectKey)
            .ToListAsync(ct);

    public Task RecordCompletedOrderAsync(string designId, CancellationToken ct = default) =>
        db.Set<Design>().Where(d => d.Id == designId)
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.CompletedOrders, d => d.CompletedOrders + 1), ct);

    public Task RecordRatingAsync(string designId, int stars, CancellationToken ct = default)
    {
        var value = Math.Clamp(stars, 1, 5);
        return db.Set<Design>().Where(d => d.Id == designId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.RatingCount, d => d.RatingCount + 1)
                .SetProperty(d => d.RatingTotal, d => d.RatingTotal + value)
                .SetProperty(d => d.AverageRating, d => (double)(d.RatingTotal + value) / (d.RatingCount + 1)), ct);
    }

    public Task SetRatingAggregateAsync(string designId, int ratingCount, int ratingTotal, CancellationToken ct = default)
    {
        var count = Math.Max(0, ratingCount);
        var total = count == 0 ? 0 : Math.Max(0, ratingTotal);
        double? avg = count == 0 ? null : (double)total / count;
        return db.Set<Design>().Where(d => d.Id == designId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(d => d.RatingCount, count)
                .SetProperty(d => d.RatingTotal, total)
                .SetProperty(d => d.AverageRating, avg), ct);
    }
}

/// <summary>The best-selling orderable designs a suggestion is picked from, with each tailor's account and business phone for screening.</summary>
internal sealed class DesignSuggestionPool(TailorFitDbContext db) : IDesignSuggestionPool
{
    public async Task<IReadOnlyList<SuggestionCandidate>> FindAsync(
        string? category, IReadOnlyCollection<string> excludeDesignIds, int size, CancellationToken ct = default)
    {
        var exclude = excludeDesignIds.ToList();
        var candidates =
            from d in db.Set<Design>().AsNoTracking()
            join p in db.Set<TailorProfile>().AsNoTracking() on d.TailorProfileId equals p.Id
            where d.Status == DesignStatus.Published && d.IsAvailable && p.Status == VerificationStatus.Verified
                && !exclude.Contains(d.Id)
            select new { Design = d, Tailor = p };
        if (category is not null && Enum.TryParse<DesignCategory>(category, ignoreCase: true, out var parsed))
            candidates = candidates.Where(c => c.Design.Category == parsed);

        return await candidates
            .OrderByDescending(c => c.Design.CompletedOrders)
            .ThenByDescending(c => c.Design.AverageRating ?? 0)
            .ThenByDescending(c => c.Design.PublishedAtUtc)
            .ThenBy(c => c.Design.Id)
            .Take(size)
            .Select(c => new SuggestionCandidate(
                c.Design.Id, c.Tailor.Id, c.Tailor.UserId, c.Tailor.BusinessPhone, c.Tailor.BusinessName, c.Design.Title,
                c.Design.Description, c.Design.Category.ToString(), c.Design.PriceMinor, c.Design.TurnaroundDays,
                c.Design.Photos.OrderBy(ph => ph.CreatedAtUtc).Select(ph => ph.ObjectKey).FirstOrDefault()))
            .ToListAsync(ct);
    }
}
