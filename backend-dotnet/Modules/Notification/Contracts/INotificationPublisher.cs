namespace TailorFit.Modules.Notification.Contracts;

/// <summary>How other modules notify people: stored in-app, pushed in real time and by FCM, optionally emailed.</summary>
public interface INotificationPublisher
{
    Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default);
    Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default);
}
