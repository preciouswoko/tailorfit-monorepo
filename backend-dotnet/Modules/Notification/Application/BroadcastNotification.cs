using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Application;

/// <summary>
/// An admin message to every user in a role (or All). The audit entry names the target role, the title and whether
/// email was sent, never the body, so the log stays free of message content that may later hold personal data.
/// </summary>
public sealed class BroadcastNotification(INotificationPublisher publisher, IAuditLog audit)
{
    public const int MaxTitleLength = 120;
    public const int MaxBodyLength = 1000;

    /// <summary>Who a broadcast can go to, spelled as the JWT role claim spells them.</summary>
    public static readonly IReadOnlyList<string> Targets = ["All", "Customer", "Tailor", "Rider", "Admin"];

    public async Task<Result<BroadcastResult>> HandleAsync(
        string adminUserId, BroadcastNotificationRequest request, CancellationToken ct = default)
    {
        var target = Targets.FirstOrDefault(t => string.Equals(t, request.TargetRole?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (target is null) return Error.Validation($"targetRole must be one of {string.Join(", ", Targets)}.");

        var title = request.Title?.Trim();
        if (string.IsNullOrEmpty(title) || title.Length > MaxTitleLength)
            return Error.Validation($"title is required and at most {MaxTitleLength} characters.");

        var body = request.Body?.Trim();
        if (string.IsNullOrEmpty(body) || body.Length > MaxBodyLength)
            return Error.Validation($"body is required and at most {MaxBodyLength} characters.");

        await publisher.NotifyRoleAsync(target, title, body, request.SendEmail, ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.NotificationBroadcast,
            AuditSubjectTypes.User,
            target,
            $"role={target}; email={(request.SendEmail ? "yes" : "no")}; title={title}",
            ct);

        return new BroadcastResult(true, target, title, request.SendEmail);
    }
}
