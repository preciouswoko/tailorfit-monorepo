namespace TailorFit.Modules.Notification.Domain;

/// <summary>
/// Per-user read marker for a notification. A role-wide broadcast can therefore be read by one user
/// without marking it read for everyone else. The composite key is (NotificationId, UserId).
/// </summary>
public sealed class NotificationRead
{
    private NotificationRead() { }

    public string NotificationId { get; private set; } = string.Empty;
    public string UserId { get; private set; } = string.Empty;
    public DateTimeOffset ReadAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static NotificationRead Mark(string notificationId, string userId) =>
        new() { NotificationId = notificationId, UserId = userId };
}
