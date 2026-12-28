using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.Notification.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T39: each completed scan is scored 0 to 100 against the same person's recent scans; a low score asks for a retake.</summary>
[Collection(IntegrationCollection.Name)]
public class ScanConsistencyTests(TailorFitApiFactory api)
{
    internal static readonly Dictionary<string, double> Body = new()
    {
        ["chestCm"] = 96.0, ["waistCm"] = 82.0, ["hipsCm"] = 98.0, ["shoulderCm"] = 44.0, ["sleeveCm"] = 61.0,
        ["neckCm"] = 38.0, ["inseamCm"] = 79.0, ["bicepCm"] = 31.0, ["wristCm"] = 17.0, ["backLengthCm"] = 43.0,
        ["topLengthCm"] = 72.0, ["outseamCm"] = 106.0, ["thighCm"] = 55.0, ["kneeCm"] = 38.0, ["ankleCm"] = 23.0,
    };

    [Fact]
    public async Task A_first_scan_has_no_score_and_saves_all_fifteen_measurements()
    {
        var owner = await CustomerAsync();

        var scan = await ScanAsync(owner, Body);

        Assert.Null(scan.ConsistencyScore);
        Assert.False(scan.RetakeRecommended);
        Assert.Empty(scan.RetakeReasons!);
        Assert.Equal(31.0, scan.Measurements!.BicepCm);
        Assert.Equal(23.0, scan.Measurements.AnkleCm);
        var sets = await owner.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets");
        var values = Assert.Single(sets!).Current.Values;
        Assert.Equal(31.0, values.BicepCm);
        Assert.Equal(17.0, values.WristCm);
        Assert.Equal(43.0, values.BackLengthCm);
        Assert.Equal(72.0, values.TopLengthCm);
        Assert.Equal(106.0, values.OutseamCm);
        Assert.Equal(55.0, values.ThighCm);
        Assert.Equal(38.0, values.KneeCm);
        Assert.Equal(23.0, values.AnkleCm);
        Assert.Equal(172.0, values.HeightCm);
    }

    [Fact]
    public async Task Every_measurement_a_scan_returns_is_saved()
    {
        var owner = await CustomerAsync();
        var fields = typeof(BodyMeasurements).GetProperties().Select(p => p.Name).ToList();
        var measured = fields.Select((name, i) => (name, i)).ToDictionary(f => char.ToLowerInvariant(f.name[0]) + f.name[1..], f => 40.5 + f.i);

        await ScanAsync(owner, measured);

        var sets = await owner.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets");
        var values = Assert.Single(sets!).Current.Values;
        Assert.Equal(41, fields.Count);
        Assert.All(fields.Select((name, i) => (name, i)),
            f => Assert.Equal(40.5 + f.i, typeof(MeasurementValuesDto).GetProperty(f.name)!.GetValue(values)));
    }

    [Fact]
    public async Task A_matching_scan_scores_high_and_an_outlier_asks_for_a_free_retake()
    {
        var owner = await CustomerAsync();
        await ScanAsync(owner, Body);

        var close = await ScanAsync(owner, Shifted(waist: 1.0, chest: -1.0));
        Assert.Equal(100, close.ConsistencyScore);
        Assert.False(close.RetakeRecommended);

        var usedBefore = (await owner.Http.GetFromJsonAsync<ScanQuotaResponse>("/api/scans/me/quota"))!.UsedThisMonth;
        var outlier = await ScanAsync(owner, GirthsScaled(1.15));

        Assert.True(outlier.ConsistencyScore < 70);
        Assert.True(outlier.RetakeRecommended);
        Assert.Contains(outlier.RetakeReasons!, r => r.StartsWith("Waist came out") && r.Contains("larger"));
        var usedAfter = (await owner.Http.GetFromJsonAsync<ScanQuotaResponse>("/api/scans/me/quota"))!.UsedThisMonth;
        Assert.Equal(usedBefore, usedAfter);
        var inbox = await owner.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        var retake = Assert.Single(inbox!, n => n.Title == "Please Retake Your Body Scan");
        Assert.DoesNotContain("cm", retake.Body);

        // A retake that confirms the new shape agrees with the flagged scan, so a real change is accepted.
        var confirmed = await ScanAsync(owner, GirthsScaled(1.16));
        Assert.False(confirmed.RetakeRecommended);
        Assert.True(confirmed.ConsistencyScore >= 90);
    }

    [Fact]
    public async Task Scans_of_different_family_members_are_not_compared()
    {
        var owner = await CustomerAsync();
        await ScanAsync(owner, Body);

        var child = await ScanAsync(owner, Body.ToDictionary(kv => kv.Key, kv => kv.Value * 0.6), targetName: "Tobi", relationship: "Child");

        Assert.Null(child.ConsistencyScore);
        Assert.False(child.RetakeRecommended);
    }

    private async Task<TestUserClient> CustomerAsync()
    {
        var owner = await api.CreateClientAsync(TestRoles.Customer);
        await owner.GrantBodyScanConsentAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var grant = await admin.Http.PostAsJsonAsync(
            $"/api/admin/scan-quota/{owner.UserId}/grants", new GrantScanQuotaRequest(10, "T39 consistency test"));
        grant.EnsureSuccessStatusCode();
        return owner;
    }

    [Fact]
    public async Task A_scan_measured_another_way_is_not_compared()
    {
        var owner = await CustomerAsync();
        await ScanAsync(owner, Body);

        var weighed = await ScanAsync(owner, GirthsScaled(1.2), method: "mediapipe_pose_silhouette_weight_v2");
        Assert.Null(weighed.ConsistencyScore);
        Assert.False(weighed.RetakeRecommended);

        var again = await ScanAsync(owner, GirthsScaled(1.2), method: "mediapipe_pose_silhouette_weight_v2");
        Assert.Equal(100, again.ConsistencyScore);
    }

    private static Dictionary<string, double> Shifted(double waist = 0, double chest = 0, double hips = 0, double thigh = 0)
    {
        var values = new Dictionary<string, double>(Body);
        values["waistCm"] += waist;
        values["chestCm"] += chest;
        values["hipsCm"] += hips;
        values["thighCm"] += thigh;
        return values;
    }

    private static Dictionary<string, double> GirthsScaled(double factor)
    {
        string[] girths = ["chestCm", "waistCm", "hipsCm", "neckCm", "bicepCm", "wristCm", "thighCm", "kneeCm", "ankleCm"];
        return Body.ToDictionary(kv => kv.Key, kv => girths.Contains(kv.Key) ? Math.Round(kv.Value * factor, 1) : kv.Value);
    }

    private Task<ScanResultResponse> ScanAsync(
        TestUserClient owner, Dictionary<string, double> measurements, string? targetName = null, string? relationship = null,
        string method = "mediapipe_pose_silhouette_v2") =>
        CompletedScanAsync(api, owner, measurements, targetName, relationship, method);

    /// <summary>A scan by a 172 cm tall <paramref name="owner"/> that the worker finished with these measurements.</summary>
    internal static async Task<ScanResultResponse> CompletedScanAsync(
        TailorFitApiFactory api, TestUserClient owner, Dictionary<string, double> measurements, string? targetName = null, string? relationship = null,
        string method = "mediapipe_pose_silhouette_v2")
    {
        var created = await owner.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(172, null, null, targetName, relationship));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var scanId = (await created.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId;

        var body = JsonSerializer.Serialize(new
        {
            scanId,
            userId = owner.UserId,
            status = "Completed",
            isEstimate = true,
            method,
            measurements,
        });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scans/{scanId}/complete")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-TailorFit-Timestamp", timestamp);
        request.Headers.Add("X-TailorFit-Signature", HmacVerifier.ComputeSignature(timestamp, body, TailorFitApiFactory.WebhookSecret));
        Assert.Equal(HttpStatusCode.OK, (await api.CreateAnonymousClient().SendAsync(request)).StatusCode);

        return (await owner.Http.GetFromJsonAsync<ScanResultResponse>($"/api/scans/{scanId}"))!;
    }
}
