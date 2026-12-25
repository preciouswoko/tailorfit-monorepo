using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

/// <summary>Firebase Cloud Messaging. A failed push is logged and never fails the caller.</summary>
public sealed class FirebasePushChannel : IPushChannel
{
    public const string AndroidChannelId = "tailorfit_alerts";
    public const string AndroidSilentChannelId = "tailorfit_silent";

    /// <summary>Devices with the sound off follow this version of each role topic instead of the normal one.</summary>
    public const string SilentTopicSuffix = "_silent";

    private readonly ILogger<FirebasePushChannel> _logger;

    public FirebasePushChannel(IConfiguration config, ILogger<FirebasePushChannel> logger)
    {
        _logger = logger;
        var credentialsPath = config["FIREBASE_CREDENTIALS_PATH"];
        if (string.IsNullOrWhiteSpace(credentialsPath) || !File.Exists(credentialsPath))
            return;

        if (FirebaseApp.DefaultInstance is null)
            FirebaseApp.Create(new AppOptions { Credential = GoogleCredential.FromFile(credentialsPath) });
        IsConfigured = true;
    }

    public bool IsConfigured { get; }

    public async Task SendToRoleTopicAsync(
        string targetRole, string title, string body, IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default)
    {
        var topic = $"tailorfit_{targetRole.ToLowerInvariant()}";
        await SendToTopicAsync(BuildMessage(title, body, topic: topic, data: data), ct);
        await SendToTopicAsync(BuildMessage(title, body, topic: topic + SilentTopicSuffix, data: data, withSound: false), ct);
    }

    private async Task SendToTopicAsync(Message message, CancellationToken ct)
    {
        try
        {
            await FirebaseMessaging.DefaultInstance.SendAsync(message, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "FCM topic push failed for {Topic}", message.Topic);
        }
    }

    public async Task<bool> SendToDeviceAsync(
        string userId, string deviceToken, bool withSound, string title, string body,
        IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default)
    {
        try
        {
            await FirebaseMessaging.DefaultInstance.SendAsync(BuildMessage(title, body, token: deviceToken, data: data, withSound: withSound), ct);
        }
        catch (FirebaseMessagingException ex) when (ex.MessagingErrorCode == MessagingErrorCode.Unregistered)
        {
            return false;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "FCM direct push failed for user {UserId}", userId);
        }
        return true;
    }

    public static Message BuildMessage(
        string title, string body, string? topic = null, string? token = null, IReadOnlyDictionary<string, string>? data = null,
        bool withSound = true) => new()
    {
        Topic = topic,
        Token = token,
        Data = data is { Count: > 0 } ? data : null,
        Notification = new FirebaseAdmin.Messaging.Notification { Title = title, Body = body },
        Android = new AndroidConfig
        {
            Priority = Priority.High,
            Notification = new AndroidNotification
            {
                ChannelId = withSound ? AndroidChannelId : AndroidSilentChannelId,
                Sound = withSound ? "default" : null
            }
        },
        Apns = new ApnsConfig
        {
            Aps = new Aps
            {
                Sound = withSound ? "default" : null
            }
        }
    };
}
