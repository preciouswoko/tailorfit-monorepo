using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Application;

public sealed class ListMyNotifications(INotificationRepository notifications)
{
    public const int PageSize = 50;

    public async Task<IReadOnlyList<NotificationResponse>> HandleAsync(string userId, string role, CancellationToken ct = default)
    {
        var records = await notifications.ListVisibleToAsync(userId, role, PageSize, ct);
        return records
            .Select(n => new NotificationResponse(n.Id, n.UserId, n.TargetRole, n.Title, n.Body, n.Read, n.CreatedAtUtc))
            .ToList();
    }
}
