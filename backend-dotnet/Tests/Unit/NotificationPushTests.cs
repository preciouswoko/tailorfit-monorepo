using FirebaseAdmin.Messaging;
using TailorFit.Modules.Notification.Infrastructure.Channels;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

public class NotificationPushTests
{
    [Fact]
    public void Push_messages_request_high_priority_alert_channel_and_default_sound()
    {
        var msg = FirebasePushChannel.BuildMessage(
            "New order",
            "A customer placed an order.",
            token: "device-token-123",
            data: new Dictionary<string, string> { ["orderId"] = "ORD-1" });

        Assert.Equal("device-token-123", msg.Token);
        Assert.Equal("New order", msg.Notification.Title);
        Assert.Equal("A customer placed an order.", msg.Notification.Body);
        Assert.NotNull(msg.Android);
        Assert.Equal(Priority.High, msg.Android.Priority);
        Assert.Equal(FirebasePushChannel.AndroidChannelId, msg.Android.Notification.ChannelId);
        Assert.Equal("default", msg.Android.Notification.Sound);
        Assert.NotNull(msg.Apns);
        Assert.Equal("default", msg.Apns.Aps.Sound);
    }

    [Fact]
    public void Silent_messages_use_the_silent_channel_and_carry_no_sound()
    {
        var msg = FirebasePushChannel.BuildMessage("New order", "Body", token: "device-token-123", withSound: false);

        Assert.Equal(FirebasePushChannel.AndroidSilentChannelId, msg.Android.Notification.ChannelId);
        Assert.Null(msg.Android.Notification.Sound);
        Assert.Null(msg.Apns.Aps.Sound);
    }
}
