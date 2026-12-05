using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Application;

public interface ITaxRuleRepository
{
    Task<(IReadOnlyList<TaxRule> Items, int Total)> ListAsync(string? countryCode, PageRequest page, CancellationToken ct = default);
    Task<IReadOnlyList<TaxRule>> ListForCountryAsync(string countryCode, CancellationToken ct = default);
    Task<TaxRule?> FindAsync(string taxRuleId, CancellationToken ct = default);
    Task<bool> AnyAsync(CancellationToken ct = default);
    void Add(TaxRule rule);
    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>The tax seeded on first start (Nigeria VAT); admins change it with a newer rule.</summary>
public sealed record TaxDefaults(string CountryCode, string Name, int RateBps);

internal static class TaxRuleMapper
{
    public static TaxRuleResponse ToResponse(this TaxRule r) => new(
        r.Id, r.CountryCode, r.Name, r.RateBps, r.AppliesToGarment, r.AppliesToDelivery, r.AppliesToServiceFee, r.EffectiveFromUtc,
        r.Reason, r.CreatedByUserId, r.CreatedAtUtc, r.RetiredAtUtc, r.RetiredByUserId, r.RetiredReason);
}

public sealed class ListTaxRules(ITaxRuleRepository rules)
{
    public async Task<PagedResponse<TaxRuleResponse>> HandleAsync(string? countryCode, PageRequest page, CancellationToken ct = default)
    {
        var country = string.IsNullOrWhiteSpace(countryCode) ? null : countryCode.Trim().ToUpperInvariant();
        var (items, total) = await rules.ListAsync(country, page, ct);
        return new PagedResponse<TaxRuleResponse>(items.Select(r => r.ToResponse()).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Adds a tax rate for a country. It applies to orders placed from its effective time; placed orders keep theirs.</summary>
public sealed class CreateTaxRule(ITaxRuleRepository rules, IAuditLog audit, TimeProvider clock)
{
    private static readonly TimeSpan BackdateTolerance = TimeSpan.FromMinutes(1);

    public async Task<Result<TaxRuleResponse>> HandleAsync(string adminUserId, CreateTaxRuleRequest request, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var effectiveFrom = request.EffectiveFromUtc ?? now;
        if (effectiveFrom < now - BackdateTolerance)
            return Error.Validation("effectiveFromUtc can't be in the past; placed orders keep the tax they were priced with.");

        var draft = new TaxRuleDraft(
            request.CountryCode ?? string.Empty, request.Name ?? string.Empty, request.RateBps, request.AppliesToGarment,
            request.AppliesToDelivery, request.AppliesToServiceFee, effectiveFrom, request.Reason ?? string.Empty);
        var problem = draft.Validate();
        if (problem is not null) return Error.Validation(problem);

        var rule = TaxRule.Create(draft, adminUserId, now);
        rules.Add(rule);
        await rules.SaveChangesAsync(ct);

        await audit.RecordAsync(
            adminUserId, AuditActions.TaxRuleCreated, AuditSubjectTypes.TaxRule, rule.Id,
            $"country={rule.CountryCode}; name={rule.Name}; rateBps={rule.RateBps}; garment={rule.AppliesToGarment}; " +
            $"delivery={rule.AppliesToDelivery}; serviceFee={rule.AppliesToServiceFee}; from={rule.EffectiveFromUtc:O}; reason={rule.Reason}",
            ct);
        return rule.ToResponse();
    }
}

public sealed class RetireTaxRule(ITaxRuleRepository rules, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<TaxRuleResponse>> HandleAsync(string adminUserId, string taxRuleId, RetireTaxRuleRequest request, CancellationToken ct = default)
    {
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");

        var rule = await rules.FindAsync(taxRuleId, ct);
        if (rule is null) return Error.NotFound();
        if (rule.IsRetired) return Error.Conflict("Tax rule is already retired.");

        rule.Retire(adminUserId, request.Reason, clock.GetUtcNow());
        await rules.SaveChangesAsync(ct);
        await audit.RecordAsync(adminUserId, AuditActions.TaxRuleRetired, AuditSubjectTypes.TaxRule, rule.Id, $"reason: {request.Reason}", ct);
        return rule.ToResponse();
    }
}

/// <summary>
/// Seeds the configured default tax once, when one is configured (rate above zero) and no tax rule exists at all.
/// With no default, orders carry no tax until an admin adds a rule for the country.
/// </summary>
public sealed class TaxSeeder(ITaxRuleRepository rules, TaxDefaults defaults, TimeProvider clock)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (defaults.RateBps <= 0 || await rules.AnyAsync(ct)) return;
        rules.Add(TaxRule.Create(
            new TaxRuleDraft(defaults.CountryCode, defaults.Name, defaults.RateBps, true, true, true, DateTimeOffset.UnixEpoch,
                "Launch default; confirm with TailorFit's tax adviser"),
            PricingSeeder.SystemUserId, clock.GetUtcNow()));
        await rules.SaveChangesAsync(ct);
    }
}
