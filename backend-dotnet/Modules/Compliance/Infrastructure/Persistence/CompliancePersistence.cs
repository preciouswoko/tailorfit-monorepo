using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Compliance.Application;
using TailorFit.Modules.Compliance.Domain;

namespace TailorFit.Modules.Compliance.Infrastructure.Persistence;

internal sealed class NextOfKinConfiguration : IEntityTypeConfiguration<NextOfKin>
{
    public void Configure(EntityTypeBuilder<NextOfKin> builder)
    {
        builder.ToTable("NextOfKin");
        builder.HasKey(k => k.UserId);
        builder.Property(k => k.UserId).HasMaxLength(64);
        builder.Property(k => k.FullName).HasMaxLength(ComplianceValues.MaxNameLength);
        builder.Property(k => k.Relationship).HasMaxLength(ComplianceValues.MaxRelationshipLength);
        builder.Property(k => k.PhoneNumber).HasMaxLength(16);
        builder.Property(k => k.Address).HasMaxLength(ComplianceValues.MaxAddressLength);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class GuarantorConfiguration : IEntityTypeConfiguration<Guarantor>
{
    public void Configure(EntityTypeBuilder<Guarantor> builder)
    {
        builder.ToTable("Guarantors");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.UserId).HasMaxLength(64);
        builder.Property(g => g.FullName).HasMaxLength(ComplianceValues.MaxNameLength);
        builder.Property(g => g.PhoneNumber).HasMaxLength(16);
        builder.Property(g => g.Email).HasMaxLength(254);
        builder.Property(g => g.Address).HasMaxLength(ComplianceValues.MaxAddressLength);
        builder.Property(g => g.Occupation).HasMaxLength(ComplianceValues.MaxOccupationLength);
        builder.Property(g => g.Relationship).HasMaxLength(ComplianceValues.MaxRelationshipLength);
        builder.Property(g => g.IdType).HasConversion<string>().HasMaxLength(16);
        builder.Property(g => g.IdNumber).HasMaxLength(ComplianceValues.MaxIdNumberLength);
        builder.Property(g => g.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(g => g.InvestigationNotes).HasMaxLength(Guarantor.MaxNotesLength);
        builder.Property(g => g.RejectionReason).HasMaxLength(Guarantor.MaxReasonLength);
        builder.Property(g => g.DecidedBy).HasMaxLength(64);
        builder.Ignore(g => g.IsEditableByUser);
        builder.Ignore(g => g.CanReject);

        // One guarantor per slot per user: two racing adds can't both take the last slot.
        builder.HasIndex(g => new { g.UserId, g.Slot }).IsUnique().HasFilter("\"RemovedAtUtc\" IS NULL");
        builder.HasIndex(g => new { g.Status, g.SubmittedAtUtc });
        builder.HasIndex(g => g.PhoneNumber);
        builder.HasIndex(g => g.IdNumber);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class BlacklistEntryConfiguration : IEntityTypeConfiguration<BlacklistEntry>
{
    public void Configure(EntityTypeBuilder<BlacklistEntry> builder)
    {
        builder.ToTable("BlacklistEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(e => e.Value).HasMaxLength(BlacklistEntry.MaxValueLength);
        builder.Property(e => e.Reason).HasMaxLength(BlacklistEntry.MaxReasonLength);
        builder.Property(e => e.Evidence).HasMaxLength(BlacklistEntry.MaxEvidenceLength);
        builder.Property(e => e.CreatedBy).HasMaxLength(64);
        builder.Property(e => e.RemovedBy).HasMaxLength(64);
        builder.Property(e => e.RemovalReason).HasMaxLength(BlacklistEntry.MaxReasonLength);
        builder.Ignore(e => e.IsActive);

        // At most one active entry per value; also the index the sign-in check uses.
        builder.HasIndex(e => new { e.Kind, e.Value }).IsUnique().HasFilter("\"RemovedAtUtc\" IS NULL");
        builder.HasIndex(e => e.CreatedAtUtc);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal static class SafeSave
{
    /// <summary>False on a lost race (row version or unique index); the unit of work is cleared.</summary>
    public static async Task<bool> TrySaveAsync(this TailorFitDbContext db, CancellationToken ct)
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

internal sealed class NextOfKinRepository(TailorFitDbContext db) : INextOfKinRepository
{
    public Task<NextOfKin?> FindAsync(string userId, CancellationToken ct = default) =>
        db.Set<NextOfKin>().FirstOrDefaultAsync(k => k.UserId == userId, ct);

    public void Add(NextOfKin nextOfKin) => db.Set<NextOfKin>().Add(nextOfKin);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveAsync(ct);
}

internal sealed class GuarantorRepository(TailorFitDbContext db) : IGuarantorRepository
{
    private DbSet<Guarantor> Guarantors => db.Set<Guarantor>();

    public async Task<IReadOnlyList<Guarantor>> ListForUserAsync(string userId, CancellationToken ct = default) =>
        await Guarantors.Where(g => g.UserId == userId && g.RemovedAtUtc == null).OrderBy(g => g.Slot).ToListAsync(ct);

    public Task<Guarantor?> FindAsync(string guarantorId, CancellationToken ct = default) =>
        Guarantors.FirstOrDefaultAsync(g => g.Id == guarantorId, ct);

    public async Task<PagedResponse<Guarantor>> ListByStatusAsync(GuarantorStatus status, PageRequest page, CancellationToken ct = default)
    {
        var query = Guarantors.AsNoTracking().Where(g => g.Status == status && g.RemovedAtUtc == null);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(g => g.SubmittedAtUtc).ThenBy(g => g.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return new PagedResponse<Guarantor>(items, page.Page, page.PageSize, total);
    }

    public void Add(Guarantor guarantor) => Guarantors.Add(guarantor);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveAsync(ct);
}

internal sealed class BlacklistRepository(TailorFitDbContext db) : IBlacklistRepository
{
    private DbSet<BlacklistEntry> Entries => db.Set<BlacklistEntry>();

    public async Task<bool> AnyActiveAsync(IReadOnlyCollection<(BlacklistKind Kind, string Value)> values, CancellationToken ct = default)
    {
        foreach (var group in values.GroupBy(v => v.Kind))
        {
            var kind = group.Key;
            var candidates = group.Select(v => v.Value).Distinct().ToList();
            if (await Entries.AnyAsync(e => e.Kind == kind && e.RemovedAtUtc == null && candidates.Contains(e.Value), ct))
                return true;
        }
        return false;
    }

    public Task<BlacklistEntry?> FindAsync(string entryId, CancellationToken ct = default) =>
        Entries.FirstOrDefaultAsync(e => e.Id == entryId, ct);

    public async Task<PagedResponse<BlacklistEntry>> ListAsync(
        BlacklistKind? kind, string? search, bool includeRemoved, PageRequest page, CancellationToken ct = default)
    {
        var query = Entries.AsNoTracking();
        if (kind is not null) query = query.Where(e => e.Kind == kind);
        if (!includeRemoved) query = query.Where(e => e.RemovedAtUtc == null);
        if (search is not null)
        {
            var pattern = $"%{search.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            query = query.Where(e => EF.Functions.ILike(e.Value, pattern) || EF.Functions.ILike(e.Reason, pattern));
        }

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(e => e.CreatedAtUtc).ThenByDescending(e => e.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return new PagedResponse<BlacklistEntry>(items, page.Page, page.PageSize, total);
    }

    public void Add(BlacklistEntry entry) => Entries.Add(entry);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveAsync(ct);
}
