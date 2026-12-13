using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Infrastructure.Persistence;

internal sealed class TailorMatchingSettingsConfiguration : IEntityTypeConfiguration<TailorMatchingSettings>
{
    public void Configure(EntityTypeBuilder<TailorMatchingSettings> builder)
    {
        builder.ToTable("TailorMatchingSettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasMaxLength(16);
        builder.Property(s => s.UpdatedByUserId).HasMaxLength(64);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class TailorMatchingRepository(TailorFitDbContext db, TimeProvider clock) : ITailorMatchingRepository
{
    private const string UniqueViolation = "23505";

    private DbSet<TailorMatchingSettings> Settings => db.Set<TailorMatchingSettings>();

    public async Task<TailorMatchingSettings> ReadSettingsAsync(CancellationToken ct = default) =>
        await Settings.AsNoTracking().FirstOrDefaultAsync(s => s.Id == TailorMatchingSettings.SingletonId, ct)
        ?? TailorMatchingSettings.Default(clock.GetUtcNow());

    public async Task<TailorMatchingSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        var row = await Settings.FirstOrDefaultAsync(s => s.Id == TailorMatchingSettings.SingletonId, ct);
        if (row is not null) return row;

        row = TailorMatchingSettings.Default(clock.GetUtcNow());
        Settings.Add(row);
        return row;
    }

    public async Task<IReadOnlyList<TailorMatchCandidate>> FindCandidatesInBoxAsync(
        GeoBoundingBox box,
        DesignCategory? category,
        int? maxLeadTimeDays,
        CancellationToken ct = default)
    {
        var profiles = db.Set<TailorProfile>().AsNoTracking()
            .Where(p => p.Status == VerificationStatus.Verified
                && p.Latitude >= box.MinLatitude
                && p.Latitude <= box.MaxLatitude
                && p.Longitude >= box.MinLongitude
                && p.Longitude <= box.MaxLongitude);

        if (maxLeadTimeDays is { } maxDays)
            profiles = profiles.Where(p => p.LeadTimeDays <= maxDays);

        if (category is { } requiredCategory)
        {
            profiles = profiles.Where(p => db.Set<Design>().Any(d =>
                d.TailorProfileId == p.Id
                && d.Status == DesignStatus.Published
                && d.Category == requiredCategory));
        }

        var rows = await profiles
            .Select(p => new
            {
                p.Id,
                p.UserId,
                p.BusinessName,
                p.City,
                p.CountryCode,
                p.Latitude,
                p.Longitude,
                p.PriceBand,
                p.LeadTimeDays,
                p.BusinessPhone,
                CoverPhotoKey = p.Photos
                    .OrderBy(x => x.CreatedAtUtc)
                    .Select(x => x.ObjectKey)
                    .FirstOrDefault(),
            })
            .ToListAsync(ct);

        if (rows.Count == 0) return [];

        var profileIds = rows.Select(r => r.Id).ToList();
        var designStats = await db.Set<Design>().AsNoTracking()
            .Where(d => profileIds.Contains(d.TailorProfileId))
            .Select(d => new { d.TailorProfileId, d.AverageRating, d.RatingCount, d.CompletedOrders })
            .ToListAsync(ct);

        var statsByTailor = designStats
            .GroupBy(d => d.TailorProfileId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => TailorMatcher.AggregateDesigns(g.Select(d => (d.AverageRating, d.RatingCount, d.CompletedOrders))),
                StringComparer.Ordinal);

        return rows.Select(r =>
        {
            var stats = statsByTailor.GetValueOrDefault(r.Id) ?? new TailorRatingAggregate(null, 0, 0);
            return new TailorMatchCandidate(
                r.Id,
                r.UserId,
                r.BusinessName,
                r.City,
                r.CountryCode,
                r.Latitude,
                r.Longitude,
                r.PriceBand,
                r.LeadTimeDays,
                r.BusinessPhone,
                r.CoverPhotoKey,
                stats.AverageRating,
                stats.RatingCount,
                stats.CompletedOrders);
        }).ToList();
    }

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: PostgresException { SqlState: UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
