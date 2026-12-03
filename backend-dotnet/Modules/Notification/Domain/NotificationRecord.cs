namespace TailorFit.Modules.Notification.Domain;

public sealed class NotificationRecord
{
    private NotificationRecord() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N")[..12];
    public string? UserId { get; private set; }
    public string TargetRole { get; private set; } = TargetRoles.All;
    public string Title { get; private set; } = string.Empty;
    public string Body { get; private set; } = string.Empty;
    public bool Read { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static NotificationRecord ForRole(string targetRole, string title, string body) =>
        new() { TargetRole = targetRole, Title = title, Body = body };

    public static NotificationRecord ForUser(string userId, string role, string title, string body) =>
        new() { UserId = userId, TargetRole = role, Title = title, Body = body };
}

public static class TargetRoles
{
    public const string All = "All";

    public static bool IsAll(string role) => role.Equals(All, StringComparison.OrdinalIgnoreCase);
}
