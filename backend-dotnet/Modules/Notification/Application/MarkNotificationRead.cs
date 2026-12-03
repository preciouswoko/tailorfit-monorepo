using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Application;

/// <summary>
/// Marks a notification read for the caller only. A missing notification, another user's direct
/// notification and another role's broadcast are all indistinguishable (404) so ids cannot be probed.
/// </summary>
public sealed class MarkNotificationRead(INotificationRepository notifications)
{
    public async Task<Result<bool>> HandleAsync(string userId, string role, string notificationId, CancellationToken ct = default)
    {
        var notification = await notifications.FindVisibleToAsync(notificationId, userId, role, ct);
        if (notification is null) return Error.NotFound();

        if (await notifications.IsReadAsync(notificationId, userId, ct))
            return true;

        await notifications.AddReadAsync(NotificationRead.Mark(notificationId, userId), ct);
        return true;
    }
}
