namespace TailorFit.Modules.Notification.Contracts;

/// <summary>SoundEnabled false makes pushes to this device arrive silently; apps that don't send it keep the sound.</summary>
public record RegisterDeviceTokenRequest(string FcmToken, string Platform, bool SoundEnabled = true);
public record BroadcastNotificationRequest(string TargetRole, string Title, string Body, bool SendEmail = false);

/// <summary>What was dispatched, as returned by <c>POST /api/notifications/broadcast</c>.</summary>
public record BroadcastResult(bool Dispatched, string TargetRole, string Title, bool SendEmail = false);

/// <summary>
/// What a notification is about, so the app can open it: the order and, for rider jobs and trips, the trip. Both are
/// optional; broadcasts and account notices carry neither.
/// </summary>
public record NotificationLink(string? OrderId = null, string? TripId = null)
{
    public const int MaxIdLength = 64;
}

/// <summary>Real-time payload sent over SignalR.</summary>
public record NotificationPayload(
    string Id, string TargetRole, string Title, string Body, DateTimeOffset CreatedAtUtc, string? OrderId = null, string? TripId = null);

/// <summary>A notification as returned by GET /api/notifications/me.</summary>
public record NotificationResponse(
    string Id,
    string? UserId,
    string TargetRole,
    string Title,
    string Body,
    bool Read,
    DateTimeOffset CreatedAtUtc,
    string? OrderId = null,
    string? TripId = null);

/// <summary>Result of <c>POST /api/notifications/me/read-all</c>: new read rows written.</summary>
public record NotificationsMarkedRead(int Marked);
