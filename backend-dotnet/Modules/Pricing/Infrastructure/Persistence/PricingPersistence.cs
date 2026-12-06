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

internal sealed class TaxRuleConfiguration : IEntityTypeConfiguration<TaxRule>
{
    public void Configure(EntityTypeBuilder<TaxRule> builder)
    {
        builder.ToTable("TaxRules");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Id).HasMaxLength(16);
        builder.Property(r => r.CountryCode).HasMaxLength(2);
        builder.Property(r => r.Name).HasMaxLength(TaxRule.MaxNameLength);
        builder.Property(r => r.Reason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(r => r.RetiredReason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(r => r.CreatedByUserId).HasMaxLength(64);
        builder.Property(r => r.RetiredByUserId).HasMaxLength(64);
        builder.HasIndex(r => r.CountryCode);
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(r => r.IsRetired);
    }
}

internal sealed class TaxRuleRepository(TailorFitDbContext db) : ITaxRuleRepository
{
    private DbSet<TaxRule> Rules => db.Set<TaxRule>();

    public async Task<(IReadOnlyList<TaxRule> Items, int Total)> ListAsync(string? countryCode, PageRequest page, CancellationToken ct = default)
    {
        var query = Rules.AsNoTracking();
        if (countryCode is not null) query = query.Where(r => r.CountryCode == countryCode);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(r => r.CountryCode).ThenByDescending(r => r.EffectiveFromUtc).ThenByDescending(r => r.CreatedAtUtc)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<TaxRule>> ListForCountryAsync(string countryCode, CancellationToken ct = default) =>
        await Rules.AsNoTracking().Where(r => r.CountryCode == countryCode).ToListAsync(ct);

    public Task<TaxRule?> FindAsync(string taxRuleId, CancellationToken ct = default) => Rules.FirstOrDefaultAsync(r => r.Id == taxRuleId, ct);

    public Task<bool> AnyAsync(CancellationToken ct = default) => Rules.AnyAsync(ct);

    public void Add(TaxRule rule) => Rules.Add(rule);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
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

internal sealed class DeliveryTariffConfiguration : IEntityTypeConfiguration<DeliveryTariff>
{
    public void Configure(EntityTypeBuilder<DeliveryTariff> builder)
    {
        builder.ToTable("DeliveryTariffs");
        builder.HasKey(t => t.Id);
        builder.Property(t => t.Id).HasMaxLength(16);
        builder.Property(t => t.CountryCode).HasMaxLength(2);
        builder.Property(t => t.City).HasMaxLength(DeliveryTariff.MaxCityLength);
        builder.Property(t => t.CityKey).HasMaxLength(DeliveryTariff.MaxCityLength);
        builder.Property(t => t.Currency).HasMaxLength(3);
        builder.Property(t => t.Reason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(t => t.RetiredReason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property(t => t.CreatedByUserId).HasMaxLength(64);
        builder.Property(t => t.RetiredByUserId).HasMaxLength(64);
        builder.HasIndex(t => new { t.CountryCode, t.CityKey });
        builder.Property<uint>("Version").IsRowVersion();
        builder.Ignore(t => t.IsRetired);
        builder.Ignore(t => t.Scope);
    }
}

internal sealed class DeliveryTariffRepository(TailorFitDbContext db) : IDeliveryTariffRepository
{
    private DbSet<DeliveryTariff> Tariffs => db.Set<DeliveryTariff>();

    public async Task<(IReadOnlyList<DeliveryTariff> Items, int Total)> ListAsync(string? countryCode, PageRequest page, CancellationToken ct = default)
    {
        var query = Tariffs.AsNoTracking();
        if (countryCode is not null) query = query.Where(t => t.CountryCode == countryCode);
        var total = await query.CountAsync(ct);
        var items = await query.OrderBy(t => t.CountryCode).ThenBy(t => t.CityKey)
            .ThenByDescending(t => t.EffectiveFromUtc).ThenByDescending(t => t.CreatedAtUtc)
            .Skip(page.Skip).Take(page.PageSize).ToListAsync(ct);
        return (items, total);
    }

    public async Task<IReadOnlyList<DeliveryTariff>> ListForCountryAsync(string countryCode, CancellationToken ct = default) =>
        await Tariffs.AsNoTracking().Where(t => t.CountryCode == null || t.CountryCode == countryCode).ToListAsync(ct);

    public Task<DeliveryTariff?> FindAsync(string tariffId, CancellationToken ct = default) => Tariffs.FirstOrDefaultAsync(t => t.Id == tariffId, ct);

    public Task<bool> AnyGlobalAsync(CancellationToken ct = default) => Tariffs.AnyAsync(t => t.CountryCode == null, ct);

    public void Add(DeliveryTariff tariff) => Tariffs.Add(tariff);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}

internal sealed class DeliverySettingsConfiguration : IEntityTypeConfiguration<DeliverySettings>
{
    public void Configure(EntityTypeBuilder<DeliverySettings> builder)
    {
        builder.ToTable("DeliverySettings");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Id).HasMaxLength(16);
        builder.Property(s => s.UpdatedByUserId).HasMaxLength(64);
        builder.Property(s => s.Reason).HasMaxLength(PricingRule.MaxReasonLength);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class DeliverySettingsRepository(TailorFitDbContext db) : IDeliverySettingsRepository
{
    public Task<DeliverySettings?> FindAsync(CancellationToken ct = default) =>
        db.Set<DeliverySettings>().FirstOrDefaultAsync(s => s.Id == DeliverySettings.SingletonId, ct);

    public void Add(DeliverySettings settings) => db.Set<DeliverySettings>().Add(settings);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}
