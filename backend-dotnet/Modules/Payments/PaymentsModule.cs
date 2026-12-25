using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Infrastructure;
using TailorFit.Modules.Payments.Infrastructure.Persistence;

namespace TailorFit.Modules.Payments;

/// <summary>
/// Payments: provider checkout, verified webhooks, the double-entry ledger and escrow per order, and (T24) escrow
/// release, payouts to tailors and riders, refunds and the payout freeze switch, and (T25) TailorFit Premium.
/// </summary>
public static class PaymentsModule
{
    public static IServiceCollection AddPaymentsModule(this IServiceCollection services, IConfiguration config)
    {
        services.AddMetrics();
        services.TryAddSingleton<TailorFit.BuildingBlocks.Application.TailorFitMetrics>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new PayoutOptions(
            TimeSpan.FromDays(Math.Max(1, config.GetValue("ESCROW_AUTO_RELEASE_DAYS", 3))),
            TimeSpan.FromHours(Math.Max(0, config.GetValue("PAYOUT_NEW_ACCOUNT_HOLD_HOURS", 24)))));

        services.AddHttpClient(PaystackProvider.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(20));
        services.AddSingleton<PaystackProvider>();
        services.AddSingleton<IPaymentProvider>(sp => sp.GetRequiredService<PaystackProvider>());
        services.AddSingleton<IPayoutProvider>(sp => sp.GetRequiredService<PaystackProvider>());
        services.AddSingleton<ISubscriptionProvider>(sp => sp.GetRequiredService<PaystackProvider>());
        services.AddScoped<IPaymentRepository, PaymentRepository>();
        services.AddScoped<IPayoutRepository, PayoutRepository>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, PaymentsAccountErasure>();
        services.AddScoped<ILedgerQueries, LedgerQueries>();
        services.AddScoped<IEscrow, Escrow>();
        services.AddScoped<StartOrderPayment>();
        services.AddScoped<IGuestOrderPayments, GuestOrderPayments>();
        services.AddScoped<IWishlistGiftRepository, WishlistGiftRepository>();
        services.AddScoped<WishlistGiftService>();
        services.AddScoped<IWishlistGifts>(sp => sp.GetRequiredService<WishlistGiftService>());
        services.AddScoped<IOrderStatusChangedHandler, OrderGiftListener>();
        services.AddScoped<SettlePayment>();
        services.AddScoped<HandlePaymentWebhook>();
        services.AddScoped<GetPayment>();
        services.AddScoped<GetOrderMoney>();
        services.AddScoped<ReconcilePayments>();

        services.AddScoped<OrderEscrow>();
        services.AddScoped<IOrderStatusChangedHandler, OrderMoneyListener>();
        services.AddScoped<ITripCompletedHandler, TripEarningsListener>();
        services.AddScoped<EscrowTimer>();
        services.AddScoped<PayoutSender>();
        services.AddScoped<RefundSender>();
        services.AddScoped<PayoutSweep>();
        services.AddScoped<ListPayoutBanks>();
        services.AddScoped<GetMyPayoutAccount>();
        services.AddScoped<SetMyPayoutAccount>();
        services.AddScoped<ListMyPayouts>();
        services.AddScoped<GetTailorDebt>();
        services.AddScoped<WaiveTailorDebt>();
        services.AddScoped<ConfirmScanFault>();
        services.AddScoped<ListTailorDebtors>();
        services.AddScoped<RecordTailorDebtPayment>();
        services.AddScoped<ITailorDebtReminders, TailorDebtReminders>();
        services.AddScoped<TailorDebtReminderSweep>();
        services.AddHostedService<TailorDebtReminderWorker>();
        services.AddScoped<ListPayouts>();
        services.AddScoped<ListRefunds>();
        services.AddScoped<GetMoneySummary>();
        services.AddScoped<ChangePayoutHold>();
        services.AddScoped<GetPayoutFreeze>();
        services.AddScoped<SetPayoutFreeze>();
        services.AddScoped<GetTailorAdvance>();
        services.AddScoped<SetTailorAdvance>();
        services.AddScoped<RequestRefund>();
        services.AddScoped<RetryRefund>();

        // Fabric damage invoices under the fabric liability agreement tailors and riders accept.
        services.AddSingleton(new FabricInvoiceOptions(config["FABRIC_INVOICE_PAY_TO"]));
        services.AddScoped<IFabricInvoiceRepository, FabricInvoiceRepository>();
        services.AddScoped<TailorFit.Modules.Dispatch.Contracts.IHandoverPhotoHold, UnpaidInvoiceHandoverPhotoHold>();
        services.AddScoped<GetFabricCustody>();
        services.AddScoped<IssueFabricInvoice>();
        services.AddScoped<RecordFabricInvoicePayment>();
        services.AddScoped<WaiveFabricInvoice>();
        services.AddScoped<ListFabricInvoices>();
        services.AddScoped<ListMyFabricInvoices>();

        // TailorFit Premium (T25): monthly subscriptions on Paystack plans, and what they give users.
        services.AddScoped<IPremiumRepository, PremiumRepository>();
        services.AddScoped<IPremiumAccess, PremiumAccessReader>();
        services.AddScoped<SyncPremiumSubscription>();
        services.AddScoped<SettlePremiumCharge>();
        services.AddScoped<GetMyPremium>();
        services.AddScoped<StartPremiumCheckout>();
        services.AddScoped<CancelMyPremium>();
        services.AddScoped<GetMyPremiumManageLink>();
        services.AddScoped<GetPremiumSettings>();
        services.AddScoped<SavePremiumSettings>();
        services.AddScoped<GetUserPremium>();
        services.AddScoped<SyncUserPremium>();
        services.AddHostedService<PayoutWorker>();
        return services;
    }
}
