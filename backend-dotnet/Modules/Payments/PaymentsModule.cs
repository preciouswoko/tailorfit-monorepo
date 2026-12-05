using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Infrastructure;
using TailorFit.Modules.Payments.Infrastructure.Persistence;

namespace TailorFit.Modules.Payments;

/// <summary>Payments: provider checkout, verified webhooks, the double-entry ledger and escrow per order.</summary>
public static class PaymentsModule
{
    public static IServiceCollection AddPaymentsModule(this IServiceCollection services)
    {
        services.TryAddSingleton(TimeProvider.System);
        services.AddHttpClient(PaystackProvider.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<IPaymentProvider, PaystackProvider>();
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<ILedgerQueries, LedgerQueries>();
        services.AddScoped<IEscrow, Escrow>();
        services.AddScoped<StartOrderPayment>();
        services.AddScoped<SettlePayment>();
        services.AddScoped<HandlePaymentWebhook>();
        services.AddScoped<GetPayment>();
        services.AddScoped<GetOrderMoney>();
        services.AddScoped<ReconcilePayments>();
        return services;
    }
}
