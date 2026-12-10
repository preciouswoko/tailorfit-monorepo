namespace TailorFit.Modules.Notification.Contracts;

public record RegisterDeviceTokenRequest(string FcmToken, string Platform);
public record BroadcastNotificationRequest(string TargetRole, string Title, string Body, bool SendEmail = false);

/// <summary>What was dispatched, as returned by <c>POST /api/notifications/broadcast</c>.</summary>
public record BroadcastResult(bool Dispatched, string TargetRole, string Title, bool SendEmail = false);

/// <summary>Real-time payload sent over SignalR.</summary>
public record NotificationPayload(string Id, string TargetRole, string Title, string Body, DateTimeOffset CreatedAtUtc);

/// <summary>A notification as returned by GET /api/notifications/me.</summary>
public record NotificationResponse(
    string Id,
    string? UserId,
    string TargetRole,
    string Title,
    string Body,
    bool Read,
    DateTimeOffset CreatedAtUtc);

/// <summary>Result of <c>POST /api/notifications/me/read-all</c>: new read rows written.</summary>
public record NotificationsMarkedRead(int Marked);
