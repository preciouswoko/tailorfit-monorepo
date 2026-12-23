namespace TailorFit.Modules.Notification.Contracts;

/// <summary>
/// How other modules notify people: stored in-app, pushed in real time and by FCM, optionally emailed. A
/// <see cref="NotificationLink"/> names the order or trip the notification is about, so the app can open it.
/// </summary>
public interface INotificationPublisher
{
    Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default);

    /// <summary>The same, about one order (and trip), so admins can open it from the alert.</summary>
    Task NotifyRoleAsync(
        string targetRole, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default);

    Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default);

    /// <summary>The same, about one order (and trip), so the app can open it from the notification.</summary>
    Task NotifyUserAsync(
        string userId, string role, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default);
}
