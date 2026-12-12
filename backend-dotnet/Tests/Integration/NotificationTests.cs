using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Domain;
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
    public async Task A_batch_that_collides_with_a_concurrent_read_still_saves_the_rest()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var me = await api.CreateClientAsync(TestRoles.Customer);
        var tag = Guid.NewGuid().ToString("N");
        foreach (var title in new[] { $"First {tag}", $"Second {tag}" })
        {
            (await admin.Http.PostAsJsonAsync(
                "/api/notifications/broadcast",
                new BroadcastNotificationRequest(TestRoles.Customer, title, "Body"))).EnsureSuccessStatusCode();
        }
        var ids = (await me.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!
            .Where(n => n.Title.EndsWith(tag)).Select(n => n.Id).ToList();
        Assert.Equal(2, ids.Count);

        // Another request marks the first one read after this batch was built.
        (await me.Http.PostAsync($"/api/notifications/{ids[0]}/read", null)).EnsureSuccessStatusCode();

        int saved;
        using (var scope = api.Services.CreateScope())
        {
            var repository = scope.ServiceProvider.GetRequiredService<INotificationRepository>();
            saved = await repository.AddReadsAsync(ids.Select(id => NotificationRead.Mark(id, me.UserId)).ToArray());
        }

        var mine = (await me.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!
            .Where(n => n.Title.EndsWith(tag)).ToList();
        Assert.Equal(1, saved);
        Assert.All(mine, n => Assert.True(n.Read));
    }

    [Fact]
    public async Task Marking_all_read_requires_a_signed_in_user()
    {
        var response = await api.CreateAnonymousClient().PostAsync("/api/notifications/me/read-all", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
