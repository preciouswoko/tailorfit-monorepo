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
    public async Task NotifyRoleAsync(string targetRole, string title, string body, bool sendEmail = false, CancellationToken ct = default)
    {
        var record = NotificationRecord.ForRole(targetRole, title, body);
        await notifications.AddAsync(record, ct);

        if (sendEmail && email.IsConfigured)
        {
            foreach (var address in await users.GetEmailsByRoleAsync(targetRole, ct))
                await email.SendAsync(address, title, body, ct);
        }

        await realtime.SendToRoleAsync(targetRole, ToPayload(record), ct);

        if (push.IsConfigured)
            await push.SendToRoleTopicAsync(targetRole, title, body, ct);
    }

    public async Task NotifyUserAsync(string userId, string role, string title, string body, bool sendEmail = false, CancellationToken ct = default)
    {
        var record = NotificationRecord.ForUser(userId, role, title, body);
        await notifications.AddAsync(record, ct);

        await realtime.SendToUserAsync(userId, ToPayload(record), ct);

        if (push.IsConfigured)
        {
            foreach (var token in await deviceTokens.ListTokensAsync(userId, ct))
                await push.SendToDeviceAsync(userId, token, title, body, ct);
        }

        if (sendEmail && email.IsConfigured)
        {
            var address = await users.GetEmailAsync(userId, ct);
            if (!string.IsNullOrWhiteSpace(address))
                await email.SendAsync(address, title, body, ct);
        }
    }

    private static NotificationPayload ToPayload(NotificationRecord record) =>
        new(record.Id, record.TargetRole, record.Title, record.Body, record.CreatedAtUtc);
}
