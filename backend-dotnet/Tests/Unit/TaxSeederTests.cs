using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>TailorFit launches without VAT: a tax rule is seeded only when a default rate is configured.</summary>
public class TaxSeederTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task No_tax_rule_is_seeded_without_a_configured_rate(int rateBps)
    {
        var rules = new InMemoryTaxRules();
        await new TaxSeeder(rules, new TaxDefaults("NG", "VAT", rateBps), TimeProvider.System).SeedAsync();
        Assert.Empty(rules.Items);
    }

    [Fact]
    public async Task A_configured_rate_is_seeded_once()
    {
        var rules = new InMemoryTaxRules();
        var seeder = new TaxSeeder(rules, new TaxDefaults("NG", "VAT", 750), TimeProvider.System);
        await seeder.SeedAsync();
        await seeder.SeedAsync();

        var rule = Assert.Single(rules.Items);
        Assert.Equal(("NG", 750), (rule.CountryCode, rule.RateBps));
    }

    private sealed class InMemoryTaxRules : ITaxRuleRepository
    {
        public List<TaxRule> Items { get; } = [];
        public Task<(IReadOnlyList<TaxRule> Items, int Total)> ListAsync(string? countryCode, PageRequest page, CancellationToken ct = default) =>
            Task.FromResult<(IReadOnlyList<TaxRule>, int)>((Items, Items.Count));
        public Task<IReadOnlyList<TaxRule>> ListForCountryAsync(string countryCode, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TaxRule>>(Items.Where(r => r.CountryCode == countryCode).ToList());
        public Task<TaxRule?> FindAsync(string taxRuleId, CancellationToken ct = default) => Task.FromResult(Items.FirstOrDefault(r => r.Id == taxRuleId));
        public Task<bool> AnyAsync(CancellationToken ct = default) => Task.FromResult(Items.Count > 0);
        public void Add(TaxRule rule) => Items.Add(rule);
        public Task SaveChangesAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}
