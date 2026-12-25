using System.Net.Http.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Which phones a personal push reaches, and whether it makes a sound there.</summary>
[Collection(IntegrationCollection.Name)]
public class DevicePushTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Pushes_follow_each_devices_sound_choice_and_keep_the_sound_for_older_apps()
    {
        var user = await api.CreateClientAsync(TestRoles.Customer);
        var (older, changed) = (NewToken(), NewToken());
        await RegisterAsync(user, new { fcmToken = older, platform = "android" });
        await RegisterAsync(user, new { fcmToken = changed, platform = "android", soundEnabled = true });
        await RegisterAsync(user, new { fcmToken = changed, platform = "android", soundEnabled = false });

        var push = await NotifyAsync(user.UserId);

        Assert.Equal(2, push.Sent.Count);
        Assert.True(push.Sent[older]);
        Assert.False(push.Sent[changed]);
    }

    [Fact]
    public async Task A_token_firebase_no_longer_knows_is_forgotten()
    {
        var user = await api.CreateClientAsync(TestRoles.Customer);
        var (gone, kept) = (NewToken(), NewToken());
        await RegisterAsync(user, new { fcmToken = gone, platform = "android" });
        await RegisterAsync(user, new { fcmToken = kept, platform = "ios" });

        var first = await NotifyAsync(user.UserId, unregistered: gone);
        var second = await NotifyAsync(user.UserId);

        Assert.Equal(2, first.Sent.Count);
        Assert.Equal(kept, Assert.Single(second.Sent).Key);
    }

    private static string NewToken() => $"fcm-{Guid.NewGuid():N}";

    private static async Task RegisterAsync(TestUserClient user, object request) =>
        (await user.Http.PostAsJsonAsync("/api/auth/device-token", request)).EnsureSuccessStatusCode();

    private async Task<RecordingPush> NotifyAsync(string userId, string? unregistered = null)
    {
        var push = new RecordingPush(unregistered);
        await using var host = api.WithWebHostBuilder(b => b.ConfigureTestServices(services =>
        {
            services.RemoveAll<IPushChannel>();
            services.AddSingleton<IPushChannel>(push);
        }));
        using var scope = host.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<INotificationPublisher>()
            .NotifyUserAsync(userId, TestRoles.Customer, "Order update", "Your order moved.");
        return push;
    }

    private sealed class RecordingPush(string? unregistered) : IPushChannel
    {
        /// <summary>Each token pushed to, and whether with sound.</summary>
        public Dictionary<string, bool> Sent { get; } = [];

        public bool IsConfigured => true;

        public Task SendToRoleTopicAsync(
            string targetRole, string title, string body, IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default) =>
            Task.CompletedTask;

        public Task<bool> SendToDeviceAsync(
            string userId, string deviceToken, bool withSound, string title, string body,
            IReadOnlyDictionary<string, string>? data = null, CancellationToken ct = default)
        {
            Sent[deviceToken] = withSound;
            return Task.FromResult(deviceToken != unregistered);
        }
    }
}
