namespace TailorFit.Modules.Notification.Domain;

/// <summary>A push-notification (FCM) token registered by one of a user's devices.</summary>
public sealed class DeviceToken
{
    private DeviceToken() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; private set; } = string.Empty;
    public string FcmToken { get; private set; } = string.Empty;
    public string Platform { get; private set; } = "android";

    /// <summary>False when the user turned the notification sound off on this device; pushes to it then arrive silently.</summary>
    public bool SoundEnabled { get; private set; } = true;
    public DateTimeOffset UpdatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static DeviceToken Register(string userId, string fcmToken, string platform, bool soundEnabled = true) =>
        new() { UserId = userId, FcmToken = fcmToken, Platform = platform, SoundEnabled = soundEnabled };

    public void Refresh(string platform, bool soundEnabled = true)
    {
        Platform = platform;
        SoundEnabled = soundEnabled;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }

    public void Reassign(string userId, string platform, bool soundEnabled = true)
    {
        UserId = userId;
        Platform = platform;
        SoundEnabled = soundEnabled;
        UpdatedAtUtc = DateTimeOffset.UtcNow;
    }
}
