using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Infrastructure.Persistence;

internal sealed class LegalDocumentConfiguration : IEntityTypeConfiguration<LegalDocument>
{
    public void Configure(EntityTypeBuilder<LegalDocument> builder)
    {
        builder.ToTable("LegalDocuments");
        builder.HasKey(d => d.Id);
        builder.Property(d => d.Kind).HasMaxLength(32);
        builder.Property(d => d.Version).HasMaxLength(LegalDocument.MaxVersionLength);
        builder.Property(d => d.Title).HasMaxLength(LegalDocument.MaxTitleLength);
        builder.Property(d => d.ChangeSummary).HasMaxLength(LegalDocument.MaxChangeSummaryLength);
        builder.Property(d => d.PublishedBy).HasMaxLength(64);
        builder.HasIndex(d => new { d.Kind, d.Version }).IsUnique();
        builder.HasIndex(d => new { d.Kind, d.PublishedAtUtc });
    }
}

internal sealed class TermsAcceptanceConfiguration : IEntityTypeConfiguration<TermsAcceptance>
{
    public void Configure(EntityTypeBuilder<TermsAcceptance> builder)
    {
        builder.ToTable("TermsAcceptances");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Kind).HasMaxLength(32);
        builder.Property(a => a.Version).HasMaxLength(LegalDocument.MaxVersionLength);
        builder.Property(a => a.IpAddress).HasMaxLength(64);
        builder.Property(a => a.UserAgent).HasMaxLength(TermsAcceptance.MaxUserAgentLength);
        builder.HasIndex(a => new { a.UserId, a.DocumentId }).IsUnique();
        builder.HasIndex(a => new { a.DocumentId, a.AcceptedAtUtc });
        builder.HasOne<User>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<LegalDocument>().WithMany().HasForeignKey(a => a.DocumentId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class LegalDocumentRepository(TailorFitDbContext db) : ILegalDocumentRepository
{
    private DbSet<LegalDocument> Documents => db.Set<LegalDocument>();

    public async Task<IReadOnlyList<LegalDocument>> ListCurrentAsync(CancellationToken ct = default)
    {
        // A handful of rows per kind; pick the newest of each in memory.
        var all = await Documents.AsNoTracking().ToListAsync(ct);
        return all.GroupBy(d => d.Kind)
            .Select(g => g.OrderByDescending(d => d.PublishedAtUtc).ThenByDescending(d => d.Id).First())
            .ToList();
    }

    public Task<LegalDocument?> FindAsync(string documentId, CancellationToken ct = default) =>
        Documents.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentId, ct);

    public Task<bool> AnyOfKindAsync(string kind, CancellationToken ct = default) =>
        Documents.AnyAsync(d => d.Kind == kind, ct);

    public async Task<PagedResponse<LegalDocument>> ListAsync(string? kind, PageRequest page, CancellationToken ct = default)
    {
        var query = Documents.AsNoTracking();
        if (kind is not null) query = query.Where(d => d.Kind == kind);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(d => d.PublishedAtUtc).ThenByDescending(d => d.Id)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return new PagedResponse<LegalDocument>(items, page.Page, page.PageSize, total);
    }

    public void Add(LegalDocument document) => Documents.Add(document);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveIgnoringDuplicatesAsync(ct);
}

internal sealed class TermsAcceptanceRepository(TailorFitDbContext db) : ITermsAcceptanceRepository
{
    private DbSet<TermsAcceptance> Acceptances => db.Set<TermsAcceptance>();

    public async Task<IReadOnlyList<TermsAcceptance>> ListForUserAsync(string userId, CancellationToken ct = default) =>
        await Acceptances.AsNoTracking().Where(a => a.UserId == userId).ToListAsync(ct);

    public async Task<PagedResponse<TermsAcceptanceRecordResponse>> ListForDocumentAsync(
        string documentId, PageRequest page, CancellationToken ct = default)
    {
        var query =
            from a in Acceptances.AsNoTracking()
            join u in db.Set<User>().AsNoTracking() on a.UserId equals u.Id
            where a.DocumentId == documentId
            orderby a.AcceptedAtUtc descending, a.Id descending
            select new TermsAcceptanceRecordResponse(
                a.UserId, u.Email, u.Role, a.Kind, a.Version, a.AcceptedAtUtc, a.IpAddress, a.UserAgent);

        var total = await query.CountAsync(ct);
        var items = await query.Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return new PagedResponse<TermsAcceptanceRecordResponse>(items, page.Page, page.PageSize, total);
    }

    public void Add(TermsAcceptance acceptance) => Acceptances.Add(acceptance);

    public Task<bool> TrySaveChangesAsync(CancellationToken ct = default) => db.TrySaveIgnoringDuplicatesAsync(ct);
}

internal static class DuplicateSafeSave
{
    /// <summary>Saves, or detaches the pending inserts and returns false when a unique index rejects them.</summary>
    public static async Task<bool> TrySaveIgnoringDuplicatesAsync(this TailorFitDbContext db, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            foreach (var entry in db.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;
            return false;
        }
    }
}
