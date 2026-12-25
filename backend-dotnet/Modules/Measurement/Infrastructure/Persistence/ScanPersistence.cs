using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Infrastructure.Persistence;

internal sealed class ScanJobConfiguration : IEntityTypeConfiguration<ScanJob>
{
    public void Configure(EntityTypeBuilder<ScanJob> builder)
    {
        builder.ToTable("ScanJobs");
        builder.HasKey(s => s.Id);
        builder.HasIndex(s => s.UserId);
        builder.HasIndex(s => new { s.Status, s.CreatedAtUtc });
        builder.Property(s => s.TargetSetId).HasMaxLength(16);
        builder.Property(s => s.TargetName).HasMaxLength(MeasurementSet.MaxNameLength);
        builder.Property(s => s.TargetRelationship).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.TargetGender).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.RecordedSetId).HasMaxLength(16);
        builder.Property(s => s.ComparedScanId).HasMaxLength(16);
        builder.Property(s => s.RetakeReasons).HasMaxLength(1000);
        builder.HasIndex(s => new { s.RecordedSetId, s.CompletedAtUtc });
        builder.HasIndex(s => s.CreatedAtUtc).HasFilter("\"PhotosDeletedAtUtc\" IS NULL").HasDatabaseName("IX_ScanJobs_PhotosToDelete");
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(s => s.IsFinalized);
        builder.Ignore(s => s.RetakeReasonList);
    }
}

internal sealed class ScanRepository(TailorFitDbContext db) : IScanRepository
{
    private DbSet<ScanJob> Scans => db.Set<ScanJob>();

    public Task<ScanJob?> FindAsync(string scanId, CancellationToken ct = default) =>
        Scans.FirstOrDefaultAsync(s => s.Id == scanId, ct);

    public Task<ScanJob?> FindOwnedAsync(string scanId, string userId, CancellationToken ct = default) =>
        Scans.FirstOrDefaultAsync(s => s.Id == scanId && s.UserId == userId, ct);

    public async Task<IReadOnlyList<ScanJob>> ListOwnedAsync(string userId, int limit, CancellationToken ct = default) =>
        await Scans.AsNoTracking()
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ScanJob>> ListAllOwnedAsync(string userId, CancellationToken ct = default) =>
        await Scans
            .Where(s => s.UserId == userId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ScanJob>> ListEarlierCompletedForSetAsync(
        string userId, string setId, string excludeScanId, string? method, DateTimeOffset since, int limit, CancellationToken ct = default) =>
        await Scans.AsNoTracking()
            .Where(s => s.UserId == userId
                && s.RecordedSetId == setId
                && s.Id != excludeScanId
                && s.Method == method
                && s.Status == ScanStatus.Completed
                && s.MeasurementsJson != null
                && s.CompletedAtUtc >= since)
            .OrderByDescending(s => s.CompletedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<ScanJob>> ListStaleAsync(
        DateTimeOffset processingBefore, DateTimeOffset uploadBefore, int limit, CancellationToken ct = default) =>
        await Scans.AsNoTracking()
            .Where(s =>
                (s.Status == ScanStatus.Processing && (s.ProcessingStartedAtUtc ?? s.CreatedAtUtc) < processingBefore)
                || (s.Status == ScanStatus.AwaitingUpload && s.CreatedAtUtc < uploadBefore))
            .OrderBy(s => s.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public void Add(ScanJob scan) => Scans.Add(scan);

    public void RemoveRange(IEnumerable<ScanJob> scans) => Scans.RemoveRange(scans);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception ex) when (ex is DbUpdateConcurrencyException
            || ex is DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation } })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

/// <summary>Finds finished scans whose photos are still in storage and records when they were deleted.</summary>
internal sealed class ScanPhotoRetentionStore(TailorFitDbContext db) : IScanPhotoRetentionStore
{
    public async Task<IReadOnlyList<ScanPhotos>> ListFinishedWithPhotosAsync(int limit, CancellationToken ct = default) =>
        await db.Set<ScanJob>().AsNoTracking()
            .Where(s => s.PhotosDeletedAtUtc == null && (s.Status == ScanStatus.Completed || s.Status == ScanStatus.Failed))
            .OrderBy(s => s.CreatedAtUtc)
            .Take(limit)
            .Select(s => new ScanPhotos(s.Id, s.FrontObjectKey, s.SideObjectKey))
            .ToListAsync(ct);

    public Task MarkPhotosDeletedAsync(IReadOnlyCollection<string> scanIds, DateTimeOffset now, CancellationToken ct = default) =>
        db.Set<ScanJob>()
            .Where(s => scanIds.Contains(s.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.PhotosDeletedAtUtc, now), ct);
}
