using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.Measurement.Infrastructure;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// The worker runs in the background, so a crash there sends no callback. The stale-scan sweep fails such scans and gives
/// the customer their scan back.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class StaleScanTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task A_scan_the_worker_never_answers_for_is_failed_and_its_slot_returned()
    {
        var (owner, scanId) = await StartScanAsync();
        var startedAt = DateTimeOffset.UtcNow;
        await MarkProcessingAsync(scanId, startedAt);

        await SweepAsync(startedAt.AddMinutes(ScanTimeouts.DefaultProcessingMinutes - 5));
        Assert.Equal(ScanStatus.Processing, (await GetScanAsync(owner, scanId)).Status);
        Assert.True(await HoldsSlotAsync(scanId));

        await SweepAsync(startedAt.AddMinutes(ScanTimeouts.DefaultProcessingMinutes + 1));
        var scan = await GetScanAsync(owner, scanId);
        var late = await PostCallbackAsync(scanId);

        Assert.Equal(ScanStatus.Failed, scan.Status);
        Assert.False(await HoldsSlotAsync(scanId));
        Assert.Contains(await NotificationsAsync(owner), n => n.Title == StaleScanSweep.RetryTitle && n.Body.Contains(scanId));
        Assert.Equal(HttpStatusCode.Conflict, late.StatusCode);
    }

    [Fact]
    public async Task A_scan_whose_photos_never_arrive_is_failed_quietly()
    {
        var (owner, scanId) = await StartScanAsync();
        var createdAt = DateTimeOffset.UtcNow;

        await SweepAsync(createdAt.AddMinutes(ScanTimeouts.DefaultUploadMinutes - 5));
        Assert.Equal(ScanStatus.AwaitingUpload, (await GetScanAsync(owner, scanId)).Status);

        await SweepAsync(createdAt.AddMinutes(ScanTimeouts.DefaultUploadMinutes + 1));

        Assert.Equal(ScanStatus.Failed, (await GetScanAsync(owner, scanId)).Status);
        Assert.False(await HoldsSlotAsync(scanId));
        Assert.DoesNotContain(await NotificationsAsync(owner), n => n.Title == StaleScanSweep.RetryTitle);
    }

    [Fact]
    public async Task A_scan_that_completed_in_time_is_left_alone()
    {
        var (owner, scanId) = await StartScanAsync();
        var startedAt = DateTimeOffset.UtcNow;
        await MarkProcessingAsync(scanId, startedAt);
        Assert.Equal(HttpStatusCode.OK, (await PostCallbackAsync(scanId)).StatusCode);

        await SweepAsync(startedAt.AddHours(3));

        Assert.Equal(ScanStatus.Completed, (await GetScanAsync(owner, scanId)).Status);
        Assert.True(await HoldsSlotAsync(scanId));
    }

    private async Task<(TestUserClient Owner, string ScanId)> StartScanAsync()
    {
        var owner = await api.CreateClientAsync(TestRoles.Customer);
        await owner.GrantBodyScanConsentAsync();
        var response = await owner.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(172, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (owner, (await response.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId);
    }

    /// <summary>Tests have no worker endpoint, so the hand-off DispatchScan makes is done directly.</summary>
    private async Task MarkProcessingAsync(string scanId, DateTimeOffset at)
    {
        using var scope = api.Services.CreateScope();
        var scans = scope.ServiceProvider.GetRequiredService<IScanRepository>();
        (await scans.FindAsync(scanId))!.MarkProcessing(at);
        await scans.SaveChangesAsync();
    }

    private async Task SweepAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<StaleScanSweep>().RunAsync(now);
    }

    private async Task<bool> HoldsSlotAsync(string scanId)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<IScanQuotaRepository>().FindHeldForScanAsync(scanId) is not null;
    }

    private static async Task<ScanResultResponse> GetScanAsync(TestUserClient owner, string scanId) =>
        (await owner.Http.GetFromJsonAsync<ScanResultResponse>($"/api/scans/{scanId}"))!;

    private static async Task<List<NotificationResponse>> NotificationsAsync(TestUserClient user) =>
        (await user.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;

    private Task<HttpResponseMessage> PostCallbackAsync(string scanId)
    {
        var body = JsonSerializer.Serialize(new
        {
            scanId,
            userId = "ignored",
            status = "Completed",
            isEstimate = true,
            method = "mediapipe_pose_silhouette_v1",
            measurements = new { chestCm = 96.0, waistCm = 82.0, hipsCm = 98.0, shoulderCm = 44.0, sleeveCm = 61.0, neckCm = 38.0, inseamCm = 79.0 },
        });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scans/{scanId}/complete")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-TailorFit-Timestamp", timestamp);
        request.Headers.Add("X-TailorFit-Signature", HmacVerifier.ComputeSignature(timestamp, body, TailorFitApiFactory.WebhookSecret));
        return api.CreateAnonymousClient().SendAsync(request);
    }
}
