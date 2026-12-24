using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Domain;

namespace TailorFit.Modules.Measurement.Infrastructure.Persistence;

internal sealed class MeasurementSetConfiguration : IEntityTypeConfiguration<MeasurementSet>
{
    public void Configure(EntityTypeBuilder<MeasurementSet> builder)
    {
        builder.ToTable("MeasurementSets");
        builder.HasKey(s => s.Id);
        builder.HasIndex(s => s.OwnerUserId);
        builder.Property(s => s.Name).HasMaxLength(MeasurementSet.MaxNameLength);
        builder.Property(s => s.Relationship).HasConversion<string>().HasMaxLength(16).HasDefaultValue(MeasurementRelationship.Self);
        builder.Property(s => s.Gender).HasConversion<string>().HasMaxLength(16);

        // Adding a version bumps CurrentVersionNumber; with the unique (set, number) index, two racing edits can't both win.
        builder.Property<uint>("Version").IsRowVersion();

        builder.HasMany(s => s.Versions).WithOne().HasForeignKey(v => v.MeasurementSetId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(s => s.Versions).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(s => s.Current);
    }
}

internal sealed class MeasurementVersionConfiguration : IEntityTypeConfiguration<MeasurementVersion>
{
    public void Configure(EntityTypeBuilder<MeasurementVersion> builder)
    {
        builder.ToTable("MeasurementVersions");
        builder.HasKey(v => v.Id);
        builder.HasIndex(v => new { v.MeasurementSetId, v.Number }).IsUnique();
        builder.Property(v => v.Source).HasConversion<string>().HasMaxLength(16);
        builder.Property(v => v.Notes).HasMaxLength(MeasurementEntry.MaxNotesLength);
        builder.ComplexProperty(v => v.Values);
    }
}

internal sealed class MeasurementSetRepository(TailorFitDbContext db) : IMeasurementSetRepository
{
    private DbSet<MeasurementSet> Sets => db.Set<MeasurementSet>();

    private IQueryable<MeasurementSet> WithVersions => Sets.Include(s => s.Versions);

    public async Task<IReadOnlyList<MeasurementSet>> ListOwnedAsync(string ownerUserId, CancellationToken ct = default) =>
        await WithVersions.AsNoTracking()
            .Where(s => s.OwnerUserId == ownerUserId)
            .OrderBy(s => s.CreatedAtUtc)
            .ToListAsync(ct);

    public Task<MeasurementSet?> FindFirstOwnedAsync(string ownerUserId, CancellationToken ct = default) =>
        WithVersions.Where(s => s.OwnerUserId == ownerUserId).OrderBy(s => s.CreatedAtUtc).FirstOrDefaultAsync(ct);

    public Task<MeasurementSet?> FindOwnedAsync(string setId, string ownerUserId, CancellationToken ct = default) =>
        WithVersions.FirstOrDefaultAsync(s => s.Id == setId && s.OwnerUserId == ownerUserId, ct);

    public Task<MeasurementSet?> FindAsync(string setId, CancellationToken ct = default) =>
        WithVersions.FirstOrDefaultAsync(s => s.Id == setId, ct);

    public Task<int> CountOwnedAsync(string ownerUserId, CancellationToken ct = default) =>
        Sets.CountAsync(s => s.OwnerUserId == ownerUserId, ct);

    public Task<MeasurementVersion?> FindVersionAsync(string versionId, CancellationToken ct = default) =>
        db.Set<MeasurementVersion>().AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId, ct);

    public Task<string?> FindOwnerOfVersionAsync(string versionId, CancellationToken ct = default) =>
        (from v in db.Set<MeasurementVersion>()
         join s in Sets on v.MeasurementSetId equals s.Id
         where v.Id == versionId
         select s.OwnerUserId).FirstOrDefaultAsync(ct);

    public void Add(MeasurementSet set) => Sets.Add(set);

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
