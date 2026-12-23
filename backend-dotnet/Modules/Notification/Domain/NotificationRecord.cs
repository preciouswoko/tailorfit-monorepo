namespace TailorFit.Modules.Notification.Domain;

public sealed class NotificationRecord
{
    private NotificationRecord() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N")[..12];
    public string? UserId { get; private set; }
    public string TargetRole { get; private set; } = TargetRoles.All;
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    /// <summary>The order this notification is about, so the app can open it; null for general notices.</summary>
    public string? OrderId { get; private set; }

    /// <summary>The rider trip this notification is about (job offers and trips); null otherwise.</summary>
    public string? TripId { get; private set; }

    public static NotificationRecord ForRole(string targetRole, string title, string body, string? orderId = null, string? tripId = null) =>
        new() { TargetRole = targetRole, Title = title, Body = body, OrderId = Blank(orderId), TripId = Blank(tripId) };

    public static NotificationRecord ForUser(string userId, string role, string title, string body, string? orderId = null, string? tripId = null) =>
        new() { UserId = userId, TargetRole = role, Title = title, Body = body, OrderId = Blank(orderId), TripId = Blank(tripId) };

    private static string? Blank(string? id) => string.IsNullOrWhiteSpace(id) ? null : id.Trim();
}

public static class TargetRoles
{
    public const string All = "All";

    public static bool IsAll(string role) => role.Equals(All, StringComparison.OrdinalIgnoreCase);
}
