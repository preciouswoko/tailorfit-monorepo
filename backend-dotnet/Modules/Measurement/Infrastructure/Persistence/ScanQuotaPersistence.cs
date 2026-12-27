using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Infrastructure.Persistence;

internal sealed class ScanQuotaUseConfiguration : IEntityTypeConfiguration<ScanQuotaUse>
{
    public void Configure(EntityTypeBuilder<ScanQuotaUse> builder)
    {
        builder.ToTable("ScanQuotaUses");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).HasMaxLength(32);
        builder.Property(u => u.UserId).HasMaxLength(64);
        builder.Property(u => u.ScanId).HasMaxLength(16);
        builder.Property(u => u.MonthKey).HasMaxLength(7);

        builder.HasIndex(u => u.ScanId).IsUnique();
        // Each free scan is a numbered slot for the month: two scans started at once can't both take the last one.
        builder.HasIndex(u => new { u.UserId, u.MonthKey, u.Slot }).IsUnique()
            .HasFilter("\"ReleasedAtUtc\" IS NULL AND \"Slot\" IS NOT NULL");
    }
}

internal sealed class ScanQuotaGrantConfiguration : IEntityTypeConfiguration<ScanQuotaGrant>
{
    public void Configure(EntityTypeBuilder<ScanQuotaGrant> builder)
    {
        builder.ToTable("ScanQuotaGrants");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).HasMaxLength(16);
        builder.Property(g => g.UserId).HasMaxLength(64);
        builder.Property(g => g.MonthKey).HasMaxLength(7);
        builder.Property(g => g.Reason).HasMaxLength(ScanQuotaGrant.MaxReasonLength);
        builder.Property(g => g.GrantedByUserId).HasMaxLength(64);
        builder.HasIndex(g => new { g.UserId, g.MonthKey });
    }
}

internal sealed class ScanQuotaOverrideConfiguration : IEntityTypeConfiguration<ScanQuotaOverride>
{
    public void Configure(EntityTypeBuilder<ScanQuotaOverride> builder)
    {
        builder.ToTable("ScanQuotaOverrides");
        builder.HasKey(o => o.UserId);
        builder.Property(o => o.UserId).HasMaxLength(64);
        builder.Property(o => o.Reason).HasMaxLength(ScanQuotaOverride.MaxReasonLength);
        builder.Property(o => o.UpdatedByUserId).HasMaxLength(64);
    }
}

internal sealed class ScanQuotaRepository(TailorFitDbContext db) : IScanQuotaRepository
{
    private DbSet<ScanQuotaUse> Uses => db.Set<ScanQuotaUse>();

    public async Task<IReadOnlyList<int>> ListHeldSlotsAsync(string userId, string monthKey, CancellationToken ct = default) =>
        await Uses.AsNoTracking()
            .Where(u => u.UserId == userId && u.MonthKey == monthKey && u.ReleasedAtUtc == null && u.Slot != null)
            .Select(u => u.Slot!.Value)
            .ToListAsync(ct);

    public Task<int> CountUsedAsync(string userId, string monthKey, CancellationToken ct = default) =>
        Uses.CountAsync(u => u.UserId == userId && u.MonthKey == monthKey && u.ReleasedAtUtc == null, ct);

    public async Task<IReadOnlyList<ScanQuotaGrant>> ListGrantsAsync(string userId, string monthKey, CancellationToken ct = default) =>
        await db.Set<ScanQuotaGrant>().AsNoTracking()
            .Where(g => g.UserId == userId && g.MonthKey == monthKey)
            .OrderBy(g => g.CreatedAtUtc)
            .ToListAsync(ct);

    public Task<ScanQuotaOverride?> FindOverrideAsync(string userId, CancellationToken ct = default) =>
        db.Set<ScanQuotaOverride>().FirstOrDefaultAsync(o => o.UserId == userId, ct);

    public Task<ScanQuotaUse?> FindHeldForScanAsync(string scanId, CancellationToken ct = default) =>
        Uses.FirstOrDefaultAsync(u => u.ScanId == scanId && u.ReleasedAtUtc == null, ct);

    public void Add(ScanQuotaUse use) => Uses.Add(use);

    public void Add(ScanQuotaGrant grant) => db.Set<ScanQuotaGrant>().Add(grant);

    public void Add(ScanQuotaOverride quotaOverride) => db.Set<ScanQuotaOverride>().Add(quotaOverride);

    public void Remove(ScanQuotaOverride quotaOverride) => db.Set<ScanQuotaOverride>().Remove(quotaOverride);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
