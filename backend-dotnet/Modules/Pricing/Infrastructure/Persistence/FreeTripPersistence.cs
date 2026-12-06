using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Npgsql;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Infrastructure.Persistence;

internal sealed class FreeTripGrantConfiguration : IEntityTypeConfiguration<FreeTripGrant>
{
    public void Configure(EntityTypeBuilder<FreeTripGrant> builder)
    {
        builder.ToTable("FreeTripGrants");
        builder.HasKey(g => g.Id);
        builder.Property(g => g.Id).HasMaxLength(16);
        builder.Property(g => g.CustomerUserId).HasMaxLength(64);
        builder.Property(g => g.GrantedByUserId).HasMaxLength(64);
        builder.Property(g => g.RevokedByUserId).HasMaxLength(64);
        builder.Property(g => g.Reason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(g => g.RevokeReason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.HasIndex(g => new { g.CustomerUserId, g.GrantedAtUtc });
        // Two checkouts taking the last trip of a grant: xmin lets one win.
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class FreeTripUseConfiguration : IEntityTypeConfiguration<FreeTripUse>
{
    public void Configure(EntityTypeBuilder<FreeTripUse> builder)
    {
        builder.ToTable("FreeTripUses");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Id).HasMaxLength(32);
        builder.Property(u => u.OrderId).HasMaxLength(16);
        builder.Property(u => u.CustomerUserId).HasMaxLength(64);
        builder.Property(u => u.TripKind).HasMaxLength(16);
        builder.Property(u => u.Source).HasConversion<string>().HasMaxLength(16);
        builder.Property(u => u.GrantId).HasMaxLength(16);
        builder.Property(u => u.MonthKey).HasMaxLength(7);

        builder.HasIndex(u => new { u.OrderId, u.TripKind }).IsUnique().HasFilter("\"ReleasedAtUtc\" IS NULL");
        // Each monthly free trip is a numbered slot: two checkouts can't both take the last one.
        builder.HasIndex(u => new { u.CustomerUserId, u.MonthKey, u.MonthlySlot }).IsUnique()
            .HasFilter("\"ReleasedAtUtc\" IS NULL AND \"MonthlySlot\" IS NOT NULL");
    }
}

internal sealed class FreeTripRepository(TailorFitDbContext db) : IFreeTripRepository
{
    private const string UniqueViolation = "23505";

    private DbSet<FreeTripGrant> Grants => db.Set<FreeTripGrant>();
    private DbSet<FreeTripUse> Uses => db.Set<FreeTripUse>();

    public async Task<IReadOnlyList<FreeTripGrant>> ListUsableGrantsAsync(string customerUserId, DateTimeOffset now, CancellationToken ct = default) =>
        await Grants
            .Where(g => g.CustomerUserId == customerUserId && g.RevokedAtUtc == null && g.Remaining > 0
                && (g.ExpiresAtUtc == null || g.ExpiresAtUtc > now))
            .OrderBy(g => g.ExpiresAtUtc == null).ThenBy(g => g.ExpiresAtUtc).ThenBy(g => g.GrantedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<int>> ListMonthlySlotsAsync(string customerUserId, string monthKey, CancellationToken ct = default) =>
        await Uses.AsNoTracking()
            .Where(u => u.CustomerUserId == customerUserId && u.MonthKey == monthKey && u.MonthlySlot != null && u.ReleasedAtUtc == null)
            .Select(u => u.MonthlySlot!.Value)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<FreeTripUse>> ListHeldForOrderAsync(string orderId, CancellationToken ct = default) =>
        await Uses.Where(u => u.OrderId == orderId && u.ReleasedAtUtc == null).ToListAsync(ct);

    public Task<FreeTripGrant?> FindGrantAsync(string grantId, CancellationToken ct = default) =>
        Grants.FirstOrDefaultAsync(g => g.Id == grantId, ct);

    public async Task<IReadOnlyList<FreeTripGrant>> FindGrantsAsync(IReadOnlyCollection<string> grantIds, CancellationToken ct = default) =>
        await Grants.Where(g => grantIds.Contains(g.Id)).ToListAsync(ct);

    public async Task<(IReadOnlyList<FreeTripGrant> Items, int Total)> SearchGrantsAsync(
        string? customerUserId, PageRequest page, CancellationToken ct = default)
    {
        var query = Grants.AsNoTracking();
        if (customerUserId is not null) query = query.Where(g => g.CustomerUserId == customerUserId);
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(g => g.GrantedAtUtc).ThenBy(g => g.Id).Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public void Add(FreeTripGrant grant) => Grants.Add(grant);

    public void Add(FreeTripUse use) => Uses.Add(use);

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
