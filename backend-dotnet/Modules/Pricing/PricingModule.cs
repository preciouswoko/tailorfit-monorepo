using System.Globalization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Infrastructure.Persistence;

namespace TailorFit.Modules.Pricing;

public static class PricingModule
{
    /// <summary>TailorFit's default share: 20% (decision 2: 80% tailor, 20% TailorFit).</summary>
    public const int DefaultCommissionBps = 2000;

    /// <summary>TailorFit's share of each delivery fee: 10%, like the tailor commission pattern.</summary>
    public const int DefaultRiderCommissionBps = 1000;

    /// <summary>Placeholder delivery fee per leg until set in configuration or by an admin rule.</summary>
    public const long DefaultRiderFeePerLegNgn = 2000;

    public static IServiceCollection AddPricingModule(this IServiceCollection services, IConfiguration config)
    {
        var riderFeeNgn = long.TryParse(config["PRICING_DEFAULT_RIDER_FEE_PER_LEG_NGN"], NumberStyles.None, CultureInfo.InvariantCulture, out var configured)
            ? configured
            : DefaultRiderFeePerLegNgn;

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new PricingDefaults(DefaultCommissionBps, riderFeeNgn * 100, DefaultRiderCommissionBps));
        services.AddScoped<IPricingRuleRepository, PricingRuleRepository>();
        services.AddScoped<IPricingRules, PricingResolution>();
        services.AddScoped<ListPricingRules>();
        services.AddScoped<CreatePricingRule>();
        services.AddScoped<RetirePricingRule>();
        services.AddScoped<PricingSeeder>();
        return services;
    }

    public static Task SeedPricingAsync(this IServiceProvider scopedServices, CancellationToken ct = default) =>
        scopedServices.GetRequiredService<PricingSeeder>().SeedAsync(ct);
}
