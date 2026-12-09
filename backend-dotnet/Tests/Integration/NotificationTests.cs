using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

[Collection(IntegrationCollection.Name)]
public class NotificationTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Marking_all_read_reports_new_rows_then_zero_and_stays_per_user()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var me = await api.CreateClientAsync(TestRoles.Customer);
        var other = await api.CreateClientAsync(TestRoles.Customer);
        var title = $"Customer bulletin {Guid.NewGuid():N}";

        (await admin.Http.PostAsJsonAsync(
            "/api/notifications/broadcast",
            new BroadcastNotificationRequest(TestRoles.Customer, title, "Body"))).EnsureSuccessStatusCode();

        var first = await me.Http.PostAsync("/api/notifications/me/read-all", null);
        var firstBody = await first.Content.ReadFromJsonAsync<NotificationsMarkedRead>();
        var second = await me.Http.PostAsync("/api/notifications/me/read-all", null);
        var secondBody = await second.Content.ReadFromJsonAsync<NotificationsMarkedRead>();
        var mine = (await me.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!
            .Single(n => n.Title == title);
        var theirs = (await other.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!
            .Single(n => n.Title == title);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.True(firstBody!.Marked >= 1);
        Assert.Equal(0, secondBody!.Marked);
        Assert.True(mine.Read);
        Assert.False(theirs.Read);
    }

    [Fact]
    public async Task Marking_all_read_requires_a_signed_in_user()
    {
        var response = await api.CreateAnonymousClient().PostAsync("/api/notifications/me/read-all", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
