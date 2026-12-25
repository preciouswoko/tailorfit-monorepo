using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Application;

public interface INotificationRepository
{
    Task AddAsync(NotificationRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<NotificationRecord>> ListVisibleToAsync(string userId, string role, int limit, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListReadIdsAsync(string userId, IReadOnlyCollection<string> notificationIds, CancellationToken ct = default);
    Task<NotificationRecord?> FindVisibleToAsync(string notificationId, string userId, string role, CancellationToken ct = default);
    Task<bool> IsReadAsync(string notificationId, string userId, CancellationToken ct = default);
    Task AddReadAsync(NotificationRead read, CancellationToken ct = default);
    Task<IReadOnlyList<string>> ListUnreadVisibleIdsAsync(string userId, string role, CancellationToken ct = default);
    Task<int> AddReadsAsync(IReadOnlyCollection<NotificationRead> reads, CancellationToken ct = default);
}

public interface IDeviceTokenRepository
{
    Task<DeviceToken?> FindAsync(string userId, string fcmToken, CancellationToken ct = default);
    Task<DeviceToken?> FindByTokenAsync(string fcmToken, CancellationToken ct = default);
    Task<IReadOnlyList<DeviceToken>> ListAsync(string userId, CancellationToken ct = default);

    /// <summary>Deletes a token Firebase no longer knows, at once and apart from any other pending change.</summary>
    Task RemoveAsync(string fcmToken, CancellationToken ct = default);
    void Add(DeviceToken token);
    Task SaveChangesAsync(CancellationToken ct = default);
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>In-app real-time delivery to connected clients.</summary>
public interface IRealtimeChannel
{
    Task SendToRoleAsync(string targetRole, NotificationPayload payload, CancellationToken ct = default);
    Task SendToUserAsync(string userId, NotificationPayload payload, CancellationToken ct = default);
}

/// <summary>Mobile push delivery. <c>data</c> travels as the FCM data payload (orderId, tripId) for deep links.</summary>
public interface IPushChannel
{
    bool IsConfigured { get; }
    Task SendToRoleTopicAsync(
        string targetRole, string title, string body, IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default);

    /// <summary>
    /// Sends to one device, silently unless <paramref name="withSound"/>. False when Firebase says the token is no longer
    /// registered (the app deleted it at sign-out, or was uninstalled); any other failure is only logged.
    /// </summary>
    Task<bool> SendToDeviceAsync(
        string userId, string deviceToken, bool withSound, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default);
}

/// <summary>Transactional email delivery.</summary>
public interface IEmailChannel
{
    bool IsConfigured { get; }
    Task SendAsync(string to, string subject, string text, CancellationToken ct = default);

    /// <summary>Sends an email and returns <c>true</c> only when the provider accepted it.</summary>
    async Task<bool> TrySendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        await SendAsync(to, subject, text, ct);
        return true;
    }
}
