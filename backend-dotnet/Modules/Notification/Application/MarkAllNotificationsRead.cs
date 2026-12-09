using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Application;

/// <summary>
/// Marks every notification visible to the caller read in one batch. Only notifications with no read
/// marker for this user are written, so repeating the call writes nothing and returns 0.
/// </summary>
public sealed class MarkAllNotificationsRead(INotificationRepository notifications)
{
    public async Task<int> HandleAsync(string userId, string role, CancellationToken ct = default)
    {
        var unreadIds = await notifications.ListUnreadVisibleIdsAsync(userId, role, ct);
        if (unreadIds.Count == 0) return 0;

        var reads = unreadIds.Select(id => NotificationRead.Mark(id, userId)).ToArray();
        return await notifications.AddReadsAsync(reads, ct);
    }
}
