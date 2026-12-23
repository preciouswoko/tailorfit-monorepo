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

    /// <summary>TailorFit's share of each trip fee: 10%; the rider gets 90% when the trip is completed.</summary>
    public const int DefaultRiderCommissionBps = 1000;

    /// <summary>Placeholder delivery fee per leg until set in configuration or by an admin rule.</summary>
    public const long DefaultRiderFeePerLegNgn = 2000;

    /// <summary>
    /// No tax is seeded unless PRICING_DEFAULT_VAT_BPS is set above zero: TailorFit launches without charging VAT (a
    /// small company under the Nigeria Tax Act 2025 turnover threshold) and an admin adds a tax rule when it must.
    /// </summary>
    public const int DefaultVatBps = 0;

    /// <summary>
    /// Placeholder global delivery rates (Precious's illustrative Lagos figures), seeded once until an admin sets real
    /// rates per country and city: ₦500 + ₦150/km per trip, express +₦300, and a ₦2,000 refundable extras buffer.
    /// </summary>
    public static readonly DeliveryTariffDefaults DefaultDeliveryTariff = new("NGN", 500_00, 150_00, 0, 300_00, 2_000_00);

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

        var vatBps = int.TryParse(config["PRICING_DEFAULT_VAT_BPS"], NumberStyles.None, CultureInfo.InvariantCulture, out var vat) ? vat : DefaultVatBps;
        services.AddSingleton(new TaxDefaults(config["PRICING_DEFAULT_TAX_COUNTRY"] ?? "NG", "VAT", vatBps));
        services.AddScoped<ITaxRuleRepository, TaxRuleRepository>();
        services.AddScoped<ListTaxRules>();
        services.AddScoped<CreateTaxRule>();
        services.AddScoped<RetireTaxRule>();
        services.AddScoped<TaxSeeder>();

        services.AddSingleton(DefaultDeliveryTariff);
        services.AddScoped<IDeliveryTariffRepository, DeliveryTariffRepository>();
        services.AddScoped<ListDeliveryTariffs>();
        services.AddScoped<CreateDeliveryTariff>();
        services.AddScoped<RetireDeliveryTariff>();
        services.AddScoped<DeliveryTariffSeeder>();
        services.AddScoped<IDeliverySettingsRepository, DeliverySettingsRepository>();
        services.AddScoped<GetDeliverySettings>();
        services.AddScoped<UpdateDeliverySettings>();
        services.AddScoped<IFreeTripRepository, FreeTripRepository>();
        services.AddScoped<FreeTripAllowance>();
        services.AddScoped<IFreeTrips, FreeTrips>();
        services.AddScoped<GetMyFreeTrips>();
        services.AddScoped<GrantFreeTrips>();
        services.AddScoped<ListFreeTripGrants>();
        services.AddScoped<RevokeFreeTripGrant>();

        services.AddScoped<IVoucherRepository, VoucherRepository>();
        services.AddScoped<VoucherLookup>();
        services.AddScoped<IVouchers, Vouchers>();
        services.AddScoped<ListMyVouchers>();
        services.AddScoped<SaveMyVoucher>();
        services.AddScoped<ListVouchers>();
        services.AddScoped<VoucherIssuer>();
        services.AddScoped<VoucherTailorNames>();
        services.AddScoped<CreateVoucher>();
        services.AddScoped<ListTailorVouchers>();
        services.AddScoped<CreateTailorVoucher>();
        services.AddScoped<StopTailorVoucher>();
        services.AddScoped<StopVoucher>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, PricingAccountErasure>();
        return services;
    }

    public static async Task SeedPricingAsync(this IServiceProvider scopedServices, CancellationToken ct = default)
    {
        await scopedServices.GetRequiredService<PricingSeeder>().SeedAsync(ct);
        await scopedServices.GetRequiredService<TaxSeeder>().SeedAsync(ct);
        await scopedServices.GetRequiredService<DeliveryTariffSeeder>().SeedAsync(ct);
    }
}
