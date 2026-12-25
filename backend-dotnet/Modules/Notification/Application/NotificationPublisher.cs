using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Application;

/// <summary>Stores each notification, then fans it out to the real-time, push and email channels.</summary>
public sealed class NotificationPublisher(
    INotificationRepository notifications,
    IDeviceTokenRepository deviceTokens,
    IUserDirectory users,
    IRealtimeChannel realtime,
    IPushChannel push,
    IEmailChannel email) : INotificationPublisher
{
    public Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default) =>
        SendToRoleAsync(NotificationRecord.ForRole(targetRole, title, body), sendEmail, ct);

    public Task NotifyRoleAsync(
        string targetRole, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
        SendToRoleAsync(NotificationRecord.ForRole(targetRole, title, body, Checked(link.OrderId), Checked(link.TripId)), sendEmail, ct);

    private async Task SendToRoleAsync(NotificationRecord record, bool sendEmail, CancellationToken ct)
    {
        var (targetRole, title, body) = (record.TargetRole, record.Title, record.Body);
        await notifications.AddAsync(record, ct);

        if (sendEmail && email.IsConfigured)
        {
            foreach (var address in await users.GetEmailsByRoleAsync(targetRole, ct))
                await email.SendAsync(address, title, body, ct);
        }

        await realtime.SendToRoleAsync(targetRole, ToPayload(record), ct);

        if (push.IsConfigured)
            await push.SendToRoleTopicAsync(targetRole, title, body, PushData(record), ct);
    }

    public Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default) =>
        SendToUserAsync(NotificationRecord.ForUser(userId, role, title, body), sendEmail, ct);

    public Task NotifyUserAsync(
        string userId, string role, string title, string body, NotificationLink link, bool sendEmail = false, CancellationToken ct = default) =>
        SendToUserAsync(NotificationRecord.ForUser(userId, role, title, body, Checked(link.OrderId), Checked(link.TripId)), sendEmail, ct);

    private async Task SendToUserAsync(NotificationRecord record, bool sendEmail, CancellationToken ct)
    {
        var (userId, title, body) = (record.UserId!, record.Title, record.Body);
        await notifications.AddAsync(record, ct);

        await realtime.SendToUserAsync(userId, ToPayload(record), ct);

        if (push.IsConfigured)
        {
            var data = PushData(record);
            foreach (var device in await deviceTokens.ListAsync(userId, ct))
            {
                if (!await push.SendToDeviceAsync(userId, device.FcmToken, device.SoundEnabled, title, body, data, ct))
                    await deviceTokens.RemoveAsync(device.FcmToken, ct);
            }
        }

        if (sendEmail && email.IsConfigured)
        {
            var address = await users.GetEmailAsync(userId, ct);
            if (!string.IsNullOrWhiteSpace(address))
                await email.SendAsync(address, title, body, ct);
        }
    }

    private static NotificationPayload ToPayload(NotificationRecord record) =>
        new(record.Id, record.TargetRole, record.Title, record.Body, record.CreatedAtUtc, record.OrderId, record.TripId);

    /// <summary>The FCM data payload: the notification id, and the order and trip ids when there are any.</summary>
    private static IReadOnlyDictionary<string, string> PushData(NotificationRecord record)
    {
        var data = new Dictionary<string, string> { ["notificationId"] = record.Id };
        if (record.OrderId is { } orderId) data["orderId"] = orderId;
        if (record.TripId is { } tripId) data["tripId"] = tripId;
        return data;
    }

    /// <summary>Ids come from other modules, never from users; one that is too long is a bug, so it is dropped rather than stored.</summary>
    private static string? Checked(string? id) => id is { Length: > NotificationLink.MaxIdLength } ? null : id;
}
