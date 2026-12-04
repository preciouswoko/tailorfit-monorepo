using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Application;

/// <summary>
/// An admin message to every user in a role. The audit entry names the target role and the title, never the body,
/// so the log stays free of message content that may later hold personal data.
/// </summary>
public sealed class BroadcastNotification(INotificationPublisher publisher, IAuditLog audit)
{
    public async Task<BroadcastResult> HandleAsync(
        string adminUserId, BroadcastNotificationRequest request, CancellationToken ct = default)
    {
        await publisher.NotifyRoleAsync(request.TargetRole, request.Title, request.Body, request.SendEmail, ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.NotificationBroadcast,
            AuditSubjectTypes.User,
            request.TargetRole,
            $"role={request.TargetRole}; title={request.Title}",
            ct);

        return new BroadcastResult(true, request.TargetRole, request.Title);
    }
}
