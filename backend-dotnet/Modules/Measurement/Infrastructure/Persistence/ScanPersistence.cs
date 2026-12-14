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
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(s => s.IsFinalized);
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
