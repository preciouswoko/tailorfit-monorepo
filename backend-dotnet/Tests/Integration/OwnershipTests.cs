using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Users only ever see and change their own data.</summary>
[Collection(IntegrationCollection.Name)]
public class OwnershipTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task A_customer_cannot_read_another_customers_scan()
    {
        var owner = await api.CreateClientAsync(TestRoles.Customer);
        var other = await api.CreateClientAsync(TestRoles.Customer);
        var scanId = await StartScanAsync(owner);

        var mine = await owner.Http.GetAsync($"/api/scans/{scanId}");
        var theirs = await other.Http.GetAsync($"/api/scans/{scanId}");
        var otherList = await other.Http.GetFromJsonAsync<List<ScanResultResponse>>("/api/scans/me");

        Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, theirs.StatusCode);
        Assert.Empty(otherList!);
    }

    [Fact]
    public async Task Scan_results_are_always_marked_as_estimates()
    {
        var owner = await api.CreateClientAsync(TestRoles.Customer);
        var scanId = await StartScanAsync(owner);

        var scan = await owner.Http.GetFromJsonAsync<ScanResultResponse>($"/api/scans/{scanId}");

        Assert.True(scan!.IsEstimate);
    }

    [Fact]
    public async Task Deleting_my_scan_data_removes_only_my_scans_and_photos()
    {
        var me = await api.CreateClientAsync(TestRoles.Customer);
        var other = await api.CreateClientAsync(TestRoles.Customer);
        var myScan = await StartScanAsync(me);
        var otherScan = await StartScanAsync(other);

        var response = await me.Http.DeleteAsync("/api/scans/me");
        var deleted = await response.Content.ReadFromJsonAsync<ScanDataDeletedResponse>();
        var again = await (await me.Http.DeleteAsync("/api/scans/me")).Content.ReadFromJsonAsync<ScanDataDeletedResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new ScanDataDeletedResponse(1, 2), deleted);
        Assert.Equal(new ScanDataDeletedResponse(0, 0), again);
        Assert.Contains($"uploads/{myScan}/front.jpg", api.Storage.DeletedKeys);
        Assert.Contains($"uploads/{myScan}/side.jpg", api.Storage.DeletedKeys);
        Assert.DoesNotContain(api.Storage.DeletedKeys, key => key.Contains(otherScan));
        Assert.Equal(HttpStatusCode.OK, (await other.Http.GetAsync($"/api/scans/{otherScan}")).StatusCode);
    }

    [Fact]
    public async Task Reading_a_role_broadcast_marks_it_read_only_for_that_user()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var reader = await api.CreateClientAsync(TestRoles.Rider);
        var otherRider = await api.CreateClientAsync(TestRoles.Rider);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var title = $"Riders only {Guid.NewGuid():N}";

        var broadcast = await admin.Http.PostAsJsonAsync("/api/notifications/broadcast", new BroadcastNotificationRequest(TestRoles.Rider, title, "Body"));
        Assert.Equal(HttpStatusCode.OK, broadcast.StatusCode);

        var notification = (await reader.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!.Single(n => n.Title == title);
        var tailorMark = await tailor.Http.PostAsync($"/api/notifications/{notification.Id}/read", null);
        var readerMark = await reader.Http.PostAsync($"/api/notifications/{notification.Id}/read", null);

        Assert.Equal(HttpStatusCode.NotFound, tailorMark.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, readerMark.StatusCode);
        Assert.True(await IsReadAsync(reader, title));
        Assert.False(await IsReadAsync(otherRider, title));
    }

    private static async Task<string> StartScanAsync(TestUserClient user)
    {
        await user.GrantBodyScanConsentAsync();
        var response = await user.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(175, 70));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId;
    }

    private static async Task<bool> IsReadAsync(TestUserClient user, string title) =>
        (await user.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!.Single(n => n.Title == title).Read;
}
