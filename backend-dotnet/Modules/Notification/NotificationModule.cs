using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Infrastructure.Channels;
using TailorFit.Modules.Notification.Infrastructure.Persistence;
using TailorFit.Modules.Notification.Infrastructure.Realtime;

namespace TailorFit.Modules.Notification;

public static class NotificationModule
{
    public static IServiceCollection AddNotificationModule(this IServiceCollection services)
    {
        services.AddSignalR();
        services.AddHttpClient();
        services.AddScoped<INotificationRepository, NotificationRepository>();
        services.AddScoped<IDeviceTokenRepository, DeviceTokenRepository>();
        services.AddSingleton<IRealtimeChannel, SignalRRealtimeChannel>();
        services.AddSingleton<ILiveUpdates, SignalRLiveUpdates>();
        services.AddSingleton<IPushChannel, FirebasePushChannel>();
        // Resend when RESEND_API_KEY is set; otherwise plain SMTP when SMTP_HOST is set (free-tier staging, T44b).
        services.AddSingleton<ResendEmailChannel>();
        services.AddSingleton<SmtpEmailChannel>();
        services.AddSingleton<IEmailChannel>(sp =>
        {
            var resend = sp.GetRequiredService<ResendEmailChannel>();
            if (resend.IsConfigured) return resend;
            var smtp = sp.GetRequiredService<SmtpEmailChannel>();
            return smtp.IsConfigured ? smtp : resend;
        });
        services.AddScoped<INotificationPublisher, NotificationPublisher>();
        services.AddScoped<TailorFit.Modules.Identity.Contracts.IAccountErasure, NotificationAccountErasure>();
        services.AddSingleton<ITransactionalEmail, TransactionalEmail>();
        services.AddScoped<ListMyNotifications>();
        services.AddScoped<MarkNotificationRead>();
        services.AddScoped<MarkAllNotificationsRead>();
        services.AddScoped<RegisterDeviceToken>();
        services.AddScoped<BroadcastNotification>();
        services.AddScoped<IAppContentRepository, AppContentRepository>();
        services.AddScoped<AppContentMapper>();
        services.AddScoped<GetPublicOnboardingSlides>();
        services.AddScoped<GetMyActivePopups>();
        services.AddScoped<GetMyPromoBanners>();
        services.AddScoped<DismissPopup>();
        services.AddScoped<SubmitPopupResponse>();
        services.AddScoped<ManageOnboardingSlides>();
        services.AddScoped<ManagePopupCampaigns>();
        return services;
    }

    public static IEndpointRouteBuilder MapNotificationHub(this IEndpointRouteBuilder endpoints, string path)
    {
        endpoints.MapHub<TailorFitHub>(path);
        return endpoints;
    }
}
