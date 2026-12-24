using FirebaseAdmin;
using FirebaseAdmin.Messaging;
using Google.Apis.Auth.OAuth2;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

/// <summary>Firebase Cloud Messaging. A failed push is logged and never fails the caller.</summary>
public sealed class FirebasePushChannel : IPushChannel
{
    public const string AndroidChannelId = "tailorfit_alerts";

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
        try
        {
            await FirebaseMessaging.DefaultInstance.SendAsync(BuildMessage(title, body, topic: topic, data: data), ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "FCM topic push failed for {Topic}", topic);
        }
    }

    public async Task SendToDeviceAsync(
        string userId, string deviceToken, string title, string body, IReadOnlyDictionary<string, string>? data = null,
        CancellationToken ct = default)
    {
        try
        {
            await FirebaseMessaging.DefaultInstance.SendAsync(BuildMessage(title, body, token: deviceToken, data: data), ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "FCM direct push failed for user {UserId}", userId);
        }
    }

    public static Message BuildMessage(
        string title, string body, string? topic = null, string? token = null, IReadOnlyDictionary<string, string>? data = null) => new()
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
                ChannelId = AndroidChannelId,
                Sound = "default"
            }
        },
        Apns = new ApnsConfig
        {
            Aps = new Aps
            {
                Sound = "default"
            }
        }
    };
}
