using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Infrastructure.Persistence;

internal sealed class PricingRuleConfiguration : IEntityTypeConfiguration<PricingRule>
{
    public void Configure(EntityTypeBuilder<PricingRule> builder)
    {
        builder.ToTable("PricingRules");
        builder.HasKey(r => r.Id);
        builder.HasIndex(r => new { r.Scope, r.SubjectUserId });
        builder.Property(r => r.Scope).HasConversion<string>().HasMaxLength(16);
        builder.Property(r => r.Currency).HasMaxLength(3);
        builder.Property(r => r.Reason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(r => r.RetiredReason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(r => r.IsRetired);
    }
}

internal sealed class PricingRuleRepository(TailorFitDbContext db) : IPricingRuleRepository
{
    private DbSet<PricingRule> Rules => db.Set<PricingRule>();

    public async Task<(IReadOnlyList<PricingRule> Items, int Total)> ListAsync(
        PricingScope? scope, string? subjectUserId, PageRequest page, CancellationToken ct = default)
    {
        var query = Rules.AsNoTracking();
        if (scope is { } s) query = query.Where(r => r.Scope == s);
        if (subjectUserId is not null) query = query.Where(r => r.SubjectUserId == subjectUserId);

        var total = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(r => r.CreatedAtUtc)
            .ThenBy(r => r.Id)
            .Skip(page.Skip)
            .Take(page.PageSize)
            .ToListAsync(ct);
        return (items, total);
    }

    public Task<PricingRule?> FindAsync(string ruleId, CancellationToken ct = default) =>
        Rules.FirstOrDefaultAsync(r => r.Id == ruleId, ct);

    public async Task<IReadOnlyList<PricingRule>> ListRelevantAsync(PricingParties parties, CancellationToken ct = default) =>
        await Rules.AsNoTracking()
            .Where(r => r.Scope == PricingScope.Global
                || (r.Scope == PricingScope.Customer && r.SubjectUserId == parties.CustomerUserId)
                || (r.Scope == PricingScope.Tailor && r.SubjectUserId == parties.TailorUserId)
                || (r.Scope == PricingScope.Rider && parties.RiderUserId != null && r.SubjectUserId == parties.RiderUserId))
            .ToListAsync(ct);

    public Task<bool> AnyGlobalAsync(CancellationToken ct = default) =>
        Rules.AnyAsync(r => r.Scope == PricingScope.Global, ct);

    public void Add(PricingRule rule) => Rules.Add(rule);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
