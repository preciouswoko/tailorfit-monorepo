using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.Measurement.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>The scan worker callback is anonymous but must carry a valid, fresh HMAC signature (AGENTS.md).</summary>
[Collection(IntegrationCollection.Name)]
public class ScanWebhookTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task A_correctly_signed_callback_completes_the_scan_once()
    {
        var (owner, scanId) = await StartScanAsync();
        var body = Payload(scanId);

        var first = await PostCallbackAsync(api.CreateAnonymousClient(), scanId, body, Now(), TailorFitApiFactory.WebhookSecret);
        var replay = await PostCallbackAsync(api.CreateAnonymousClient(), scanId, body, Now(), TailorFitApiFactory.WebhookSecret);
        var scan = await owner.Http.GetFromJsonAsync<ScanResultResponse>($"/api/scans/{scanId}");

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, replay.StatusCode);
        Assert.Equal("Completed", scan!.Status);
        Assert.True(scan.IsEstimate);
        Assert.NotNull(scan.Measurements);
    }

    [Fact]
    public async Task Raw_photos_are_deleted_once_the_scan_has_finished_and_unfinished_scans_keep_theirs()
    {
        var (owner, finishedId) = await StartScanAsync();
        var (_, waitingId) = await StartScanAsync();
        var callback = await PostCallbackAsync(api.CreateAnonymousClient(), finishedId, Payload(finishedId), Now(), TailorFitApiFactory.WebhookSecret);
        Assert.Equal(HttpStatusCode.OK, callback.StatusCode);

        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ScanPhotoRetentionSweep>().RunAsync(DateTimeOffset.UtcNow);

        Assert.Contains($"uploads/{finishedId}/front.jpg", api.Storage.DeletedKeys);
        Assert.Contains($"uploads/{finishedId}/side.jpg", api.Storage.DeletedKeys);
        Assert.DoesNotContain($"uploads/{waitingId}/front.jpg", api.Storage.DeletedKeys);
        var scan = await owner.Http.GetFromJsonAsync<ScanResultResponse>($"/api/scans/{finishedId}");
        Assert.NotNull(scan!.Measurements);
    }

    [Fact]
    public async Task A_bad_signature_is_rejected()
    {
        var (_, scanId) = await StartScanAsync();

        var response = await PostCallbackAsync(api.CreateAnonymousClient(), scanId, Payload(scanId), Now(), "wrong-secret");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_timestamp_outside_the_five_minute_window_is_rejected()
    {
        var (_, scanId) = await StartScanAsync();
        var old = DateTimeOffset.UtcNow.AddMinutes(-6).ToUnixTimeSeconds().ToString();

        var response = await PostCallbackAsync(api.CreateAnonymousClient(), scanId, Payload(scanId), old, TailorFitApiFactory.WebhookSecret);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task A_body_scanId_that_differs_from_the_url_is_rejected()
    {
        var (_, scanId) = await StartScanAsync();
        var (_, otherScanId) = await StartScanAsync();

        var response = await PostCallbackAsync(api.CreateAnonymousClient(), scanId, Payload(otherScanId), Now(), TailorFitApiFactory.WebhookSecret);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Callbacks_fail_closed_when_the_secret_is_not_configured()
    {
        var (_, scanId) = await StartScanAsync();
        await using var unconfigured = api.WithWebHostBuilder(b => b.UseSetting("MODAL_WEBHOOK_HMAC_SECRET", ""));

        var response = await PostCallbackAsync(unconfigured.CreateClient(), scanId, Payload(scanId), Now(), TailorFitApiFactory.WebhookSecret);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    private async Task<(TestUserClient Owner, string ScanId)> StartScanAsync()
    {
        var owner = await api.CreateClientAsync(TestRoles.Customer);
        await owner.GrantBodyScanConsentAsync();
        var response = await owner.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(172, null));
        return (owner, (await response.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId);
    }

    private static string Payload(string scanId) => JsonSerializer.Serialize(new
    {
        scanId,
        userId = "ignored",
        status = "Completed",
        isEstimate = true,
        method = "height-ratio",
        measurements = new { chestCm = 96.0, waistCm = 82.0, hipsCm = 98.0, shoulderCm = 44.0, sleeveCm = 61.0, neckCm = 38.0, inseamCm = 79.0 },
    });

    private static string Now() => DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();

    private static Task<HttpResponseMessage> PostCallbackAsync(HttpClient client, string scanId, string body, string timestamp, string secret)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scans/{scanId}/complete")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-TailorFit-Timestamp", timestamp);
        request.Headers.Add("X-TailorFit-Signature", HmacVerifier.ComputeSignature(timestamp, body, secret));
        return client.SendAsync(request);
    }
}
