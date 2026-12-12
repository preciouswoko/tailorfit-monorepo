namespace TailorFit.Modules.Notification.Domain;

/// <summary>A push-notification (FCM) token registered by one of a user's devices.</summary>
public sealed class DeviceToken
{
    private DeviceToken() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string FcmToken { get; private set; } = string.Empty;
    public string Platform { get; private set; } = "android";
    public DateTimeOffset UpdatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static DeviceToken Register(string userId, string fcmToken, string platform) =>
        new() { UserId = userId, FcmToken = fcmToken, Platform = platform };

    public void Refresh(string platform)
    {
        Platform = platform;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Reassign(string userId, string platform)
    {
        UserId = userId;
        Platform = platform;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }
}
