using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.DesignIdeas.Application;
using TailorFit.Modules.DesignIdeas.Domain;

namespace TailorFit.Modules.DesignIdeas.Infrastructure.Persistence;

internal sealed class DesignIdeaConfiguration : IEntityTypeConfiguration<DesignIdea>
{
    public void Configure(EntityTypeBuilder<DesignIdea> builder)
    {
        builder.ToTable("DesignIdeas");
        builder.HasKey(i => i.Id);
        builder.Property(i => i.Id).HasMaxLength(16);
        builder.Property(i => i.CustomerUserId).HasMaxLength(64);
        builder.Property(i => i.FabricObjectKey).HasMaxLength(200);
        builder.Property(i => i.FabricContentType).HasMaxLength(32);
        builder.Property(i => i.Category).HasMaxLength(32);
        builder.Property(i => i.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(i => i.JobStatus).HasConversion<string>().HasMaxLength(16);
        builder.Property(i => i.JobError).HasMaxLength(DesignIdea.MaxErrorLength);
        builder.Property(i => i.ConceptModel).HasMaxLength(64);
        builder.Property(i => i.FabricPattern).HasMaxLength(16);
        builder.Property(i => i.ChosenOptionId).HasMaxLength(16);
        builder.Property(i => i.Answers).HasJsonConversion().UsePropertyAccessMode(PropertyAccessMode.Property);
        builder.Property(i => i.FabricColours).HasJsonConversion().UsePropertyAccessMode(PropertyAccessMode.Property);
        builder.Ignore(i => i.ChosenOption);

        builder.HasIndex(i => new { i.CustomerUserId, i.CreatedAtUtc });
        builder.HasIndex(i => i.CreatedAtUtc).HasFilter("\"UsedAtUtc\" IS NULL");

        builder.HasMany<DesignIdeaOption>("_options").WithOne().HasForeignKey(o => o.DesignIdeaId).OnDelete(DeleteBehavior.Cascade);
        builder.Ignore(i => i.Options);

        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class DesignIdeaOptionConfiguration : IEntityTypeConfiguration<DesignIdeaOption>
{
    public void Configure(EntityTypeBuilder<DesignIdeaOption> builder)
    {
        builder.ToTable("DesignIdeaOptions");
        builder.HasKey(o => o.Id);
        builder.Property(o => o.Id).HasMaxLength(16);
        builder.Property(o => o.DesignIdeaId).HasMaxLength(16);
        builder.Property(o => o.Kind).HasConversion<string>().HasMaxLength(16);
        builder.Property(o => o.Title).HasMaxLength(160);
        builder.Property(o => o.ImageObjectKey).HasMaxLength(200);
        builder.Property(o => o.DesignId).HasMaxLength(16);
        builder.Property(o => o.TailorId).HasMaxLength(16);
        builder.Property(o => o.TailorBusinessName).HasMaxLength(160);
        builder.Property(o => o.Currency).HasMaxLength(3);
        builder.Property(o => o.Prompt).HasMaxLength(DesignIdea.MaxPromptLength);
        builder.Ignore(o => o.IsConcept);
        builder.HasIndex(o => new { o.DesignIdeaId, o.Kind, o.Position }).IsUnique();
    }
}

internal sealed class DesignIdeaRepository(TailorFitDbContext db) : IDesignIdeaRepository
{
    private IQueryable<DesignIdea> Ideas => db.Set<DesignIdea>().Include("_options").Where(i => i.ExpiredAtUtc == null);

    public Task<DesignIdea?> FindOwnedAsync(string ideaId, string customerUserId, CancellationToken ct = default) =>
        Ideas.FirstOrDefaultAsync(i => i.Id == ideaId && i.CustomerUserId == customerUserId, ct);

    public Task<DesignIdea?> FindAsync(string ideaId, CancellationToken ct = default) =>
        Ideas.FirstOrDefaultAsync(i => i.Id == ideaId, ct);

    public void Add(DesignIdea idea) => db.Set<DesignIdea>().Add(idea);

    public async Task<bool> TryMarkUsedAsync(string ideaId, DateTimeOffset now, CancellationToken ct = default) =>
        await db.Set<DesignIdea>()
            .Where(i => i.Id == ideaId && i.ExpiredAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedAtUtc, i => i.UsedAtUtc ?? now), ct) > 0;

    public async Task<IReadOnlyList<DesignIdea>> ListUnusedAsync(DateTimeOffset createdBefore, int limit, CancellationToken ct = default) =>
        await db.Set<DesignIdea>().AsNoTracking()
            .Where(i => i.UsedAtUtc == null && i.CreatedAtUtc < createdBefore)
            .OrderBy(i => i.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(ct);

    public async Task<bool> TryExpireAsync(string ideaId, DateTimeOffset now, CancellationToken ct = default) =>
        await db.Set<DesignIdea>()
            .Where(i => i.Id == ideaId && i.UsedAtUtc == null)
            .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiredAtUtc, i => i.ExpiredAtUtc ?? now), ct) > 0;

    public Task DeleteExpiredAsync(string ideaId, CancellationToken ct = default) =>
        db.Set<DesignIdea>()
            .Where(i => i.Id == ideaId && i.UsedAtUtc == null && i.ExpiredAtUtc != null)
            .ExecuteDeleteAsync(ct);

    private const string UniqueViolation = "23505";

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
            // Concurrency (row version) or the unique option slot: another request got there first.
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
