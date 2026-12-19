using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Infrastructure.Persistence;

internal sealed class CustomRequestConfiguration : IEntityTypeConfiguration<CustomRequest>
{
    public void Configure(EntityTypeBuilder<CustomRequest> builder)
    {
        builder.ToTable("CustomRequests");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasMaxLength(16);
        builder.Property(r => r.CustomerUserId).HasMaxLength(64);
        builder.Property(r => r.Title).HasMaxLength(CustomRequest.MaxTitleLength);
        builder.Property(r => r.Description).HasMaxLength(CustomRequest.MaxDescriptionLength);
        builder.Property(r => r.Category).HasMaxLength(32);
        builder.Property(r => r.City).HasMaxLength(CustomRequest.MaxCityLength);
        builder.Property(r => r.CountryCode).HasMaxLength(2);
        builder.Property(r => r.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.SelectedQuoteId).HasMaxLength(16);
        builder.Property(r => r.OrderId).HasMaxLength(16);
        builder.Property(r => r.DesignSpec).HasJsonConversion();
        builder.Ignore(r => r.HasPictures);

        builder.HasIndex(r => new { r.CustomerUserId, r.Status, r.CreatedAtUtc });
        builder.HasIndex(r => new { r.Status, r.ExpiresAtUtc });

        builder.HasMany(r => r.Photos).WithOne().HasForeignKey(p => p.CustomRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(r => r.Matches).WithOne().HasForeignKey(m => m.CustomRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.HasMany(r => r.Quotes).WithOne().HasForeignKey(q => q.CustomRequestId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(r => r.Photos).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(r => r.Matches).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Navigation(r => r.Quotes).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class CustomRequestPhotoConfiguration : IEntityTypeConfiguration<CustomRequestPhoto>
{
    public void Configure(EntityTypeBuilder<CustomRequestPhoto> builder)
    {
        builder.ToTable("CustomRequestPhotos");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id).HasMaxLength(16);
        builder.Property(p => p.CustomRequestId).HasMaxLength(16);
        builder.Property(p => p.ObjectKey).HasMaxLength(256);
        builder.Property(p => p.ContentType).HasMaxLength(64);
        builder.HasIndex(p => p.CustomRequestId);
    }
}

internal sealed class CustomRequestMatchConfiguration : IEntityTypeConfiguration<CustomRequestMatch>
{
    public void Configure(EntityTypeBuilder<CustomRequestMatch> builder)
    {
        builder.ToTable("CustomRequestMatches");
        builder.HasKey(m => new { m.CustomRequestId, m.TailorId });
        builder.Property(m => m.CustomRequestId).HasMaxLength(16);
        builder.Property(m => m.TailorId).HasMaxLength(16);
        builder.Property(m => m.TailorUserId).HasMaxLength(64);
        builder.Property(m => m.BusinessName).HasMaxLength(120);
        builder.Property(m => m.City).HasMaxLength(100);
        builder.Property(m => m.CoverPhotoUrl).HasMaxLength(2048);
        builder.HasIndex(m => m.TailorId);
    }
}

internal sealed class CustomRequestQuoteConfiguration : IEntityTypeConfiguration<CustomRequestQuote>
{
    public void Configure(EntityTypeBuilder<CustomRequestQuote> builder)
    {
        builder.ToTable("CustomRequestQuotes");
        builder.HasKey(q => q.Id);
        builder.Property(q => q.Id).HasMaxLength(16);
        builder.Property(q => q.CustomRequestId).HasMaxLength(16);
        builder.Property(q => q.TailorId).HasMaxLength(16);
        builder.Property(q => q.TailorUserId).HasMaxLength(64);
        builder.Property(q => q.Description).HasMaxLength(CustomRequestQuote.MaxDescriptionLength);
        builder.Property(q => q.Currency).HasMaxLength(3);
        builder.Property(q => q.Status).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(q => new { q.CustomRequestId, q.TailorId }).IsUnique();
        builder.HasIndex(q => q.TailorId);
    }
}

internal sealed class CustomRequestRepository(TailorFitDbContext db) : ICustomRequestRepository
{
    private IQueryable<CustomRequest> WithChildren => db.Set<CustomRequest>()
        .Include(r => r.Photos)
        .Include(r => r.Matches)
        .Include(r => r.Quotes)
        .AsSplitQuery();

    public Task<CustomRequest?> FindAsync(string requestId, CancellationToken ct = default) =>
        WithChildren.FirstOrDefaultAsync(r => r.Id == requestId, ct);

    public Task<CustomRequest?> FindByQuoteIdAsync(string quoteId, CancellationToken ct = default) =>
        WithChildren.FirstOrDefaultAsync(r => r.Quotes.Any(q => q.Id == quoteId), ct);

    public void Add(CustomRequest request) => db.Set<CustomRequest>().Add(request);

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

internal sealed class CustomRequestQueries(TailorFitDbContext db) : ICustomRequestQueries
{
    public async Task<(IReadOnlyList<CustomRequest> Items, int Total)> ListForCustomerAsync(
        string customerUserId, CustomRequestStatus? status, DateTimeOffset now, PageRequest page, CancellationToken ct = default)
    {
        var query = db.Set<CustomRequest>().AsNoTracking()
            .Where(r => r.CustomerUserId == customerUserId);

        if (status is CustomRequestStatus.Expired)
        {
            query = query.Where(r => r.Status == CustomRequestStatus.Expired
                || (r.Status == CustomRequestStatus.Open && r.ExpiresAtUtc != null && r.ExpiresAtUtc <= now));
        }
        else if (status is CustomRequestStatus.Open)
        {
            query = query.Where(r => r.Status == CustomRequestStatus.Open && (r.ExpiresAtUtc == null || r.ExpiresAtUtc > now));
        }
        else if (status is { } s)
        {
            query = query.Where(r => r.Status == s);
        }

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Include(r => r.Photos)
            .Include(r => r.Matches)
            .Include(r => r.Quotes)
            .AsSplitQuery()
            .ToListAsync(ct);
        return (items, total);
    }

    public async Task<(IReadOnlyList<CustomRequest> Items, int Total)> ListBoardForTailorAsync(
        string tailorId, bool? hasMaterial, string? category, bool quotedOnly, DateTimeOffset now, PageRequest page, CancellationToken ct = default)
    {
        var query = db.Set<CustomRequest>().AsNoTracking()
            .Where(r => r.Status == CustomRequestStatus.Open && (r.ExpiresAtUtc == null || r.ExpiresAtUtc > now))
            .Where(r => r.Matches.Any(m => m.TailorId == tailorId));

        if (hasMaterial is { } mat)
            query = query.Where(r => r.HasMaterial == mat);
        if (category is not null)
            query = query.Where(r => r.Category == category);
        if (quotedOnly)
            query = query.Where(r => r.Quotes.Any(q => q.TailorId == tailorId && q.Status != CustomQuoteStatus.Withdrawn));

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(r => r.PublishedAtUtc ?? r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .Include(r => r.Photos)
            .Include(r => r.Matches)
            .Include(r => r.Quotes)
            .AsSplitQuery()
            .ToListAsync(ct);
        return (items, total);
    }
}
