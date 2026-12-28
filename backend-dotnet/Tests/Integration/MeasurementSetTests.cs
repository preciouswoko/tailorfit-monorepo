using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.Measurement.Infrastructure;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>T12: versioned measurement sets, scan results as estimate versions, and the orders-facing contract.</summary>
[Collection(IntegrationCollection.Name)]
public class MeasurementSetTests(TailorFitApiFactory api)
{
    private static readonly MeasurementValuesDto Values = new(ChestCm: 96.5, WaistCm: 82, HipsCm: 98, HeightCm: 178);

    [Fact]
    public async Task Unlikely_values_are_saved_but_pointed_out_with_a_childs_range_for_a_child()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        async Task<MeasurementVersionResponse> SaveAsync(string? relationship)
        {
            var response = await customer.Http.PostAsJsonAsync("/api/measurements/sets",
                new CreateMeasurementSetRequest($"Set {relationship}", new MeasurementValuesDto(ChestCm: 44, WaistCm: 43), Relationship: relationship));
            Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<MeasurementSetResponse>())!.Current;
        }

        Assert.Equal(["chestCm", "waistCm"], (await SaveAsync("Self")).Unusual!.Select(u => u.Field));
        Assert.Empty((await SaveAsync("Child")).Unusual!);
    }

    [Fact]
    public async Task Edits_create_new_versions_and_old_versions_never_change()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var created = await CreateAsync(customer, new CreateMeasurementSetRequest(null, Values, "Prefers a relaxed chest"));
        var added = await customer.Http.PostAsJsonAsync(
            $"/api/measurements/sets/{created.SetId}/versions", new AddMeasurementVersionRequest(Values with { WaistCm = 84.04 }));
        var set = await customer.Http.GetFromJsonAsync<MeasurementSetResponse>($"/api/measurements/sets/{created.SetId}");
        var first = await customer.Http.GetFromJsonAsync<MeasurementVersionResponse>($"/api/measurements/sets/{created.SetId}/versions/1");
        var list = await customer.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets");

        Assert.Equal("My measurements", created.Name);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal(2, set!.Current.Number);
        Assert.Equal(84.0, set.Current.Values.WaistCm);
        Assert.Equal([2, 1], set.Versions.Select(v => v.Number));
        Assert.Equal(82, first!.Values.WaistCm);
        Assert.Equal("Prefers a relaxed chest", first.Notes);
        Assert.Equal("Manual", first.Source);
        Assert.False(first.IsEstimate);
        Assert.Equal(2, Assert.Single(list!).VersionCount);
    }

    [Fact]
    public async Task Every_measurement_is_saved_and_read_back()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var fields = typeof(MeasurementValuesDto).GetProperties().Where(p => p.PropertyType == typeof(double?)).ToList();
        var values = new MeasurementValuesDto();
        foreach (var (field, index) in fields.Select((f, i) => (f, i))) field.SetValue(values, 40.5 + index);

        var created = await CreateAsync(customer, new CreateMeasurementSetRequest(null, values));
        var read = await customer.Http.GetFromJsonAsync<MeasurementVersionResponse>($"/api/measurements/sets/{created.SetId}/versions/1");

        Assert.Equal(42, fields.Count);
        Assert.Equal(values, read!.Values);
    }

    [Theory]
    [InlineData("empty")]
    [InlineData("range")]
    [InlineData("name")]
    public async Task Invalid_measurements_are_rejected(string problem)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = problem switch
        {
            "empty" => new CreateMeasurementSetRequest(null, new MeasurementValuesDto()),
            "range" => new CreateMeasurementSetRequest(null, Values with { NeckCm = 0.5 }),
            _ => new CreateMeasurementSetRequest(new string('x', 61), Values),
        };

        var response = await customer.Http.PostAsJsonAsync("/api/measurements/sets", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Nobody_else_can_read_or_change_a_set()
    {
        var owner = await api.CreateClientAsync(TestRoles.Customer);
        var set = await CreateAsync(owner, new CreateMeasurementSetRequest("Me", Values));
        var other = await api.CreateClientAsync(TestRoles.Tailor);

        var read = await other.Http.GetAsync($"/api/measurements/sets/{set.SetId}");
        var version = await other.Http.GetAsync($"/api/measurements/sets/{set.SetId}/versions/1");
        var write = await other.Http.PostAsJsonAsync($"/api/measurements/sets/{set.SetId}/versions", new AddMeasurementVersionRequest(Values));
        var list = await other.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets");

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, version.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
        Assert.Empty(list!);
    }

    [Fact]
    public async Task A_user_keeps_at_most_max_sets()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        for (var i = 0; i < MeasurementSet.MaxSetsPerOwner; i++)
            await CreateAsync(customer, new CreateMeasurementSetRequest($"Person {i}", Values));

        var overflow = await customer.Http.PostAsJsonAsync("/api/measurements/sets", new CreateMeasurementSetRequest("One more", Values));

        Assert.Equal(HttpStatusCode.Conflict, overflow.StatusCode);
    }

    [Fact]
    public async Task Completed_scans_become_estimate_versions_of_the_first_set()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await customer.GrantBodyScanConsentAsync();

        await CompleteScanAsync(customer, 172);
        var afterFirst = Assert.Single((await customer.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets"))!);
        var secondScanId = await CompleteScanAsync(customer, 172);
        var set = await customer.Http.GetFromJsonAsync<MeasurementSetResponse>($"/api/measurements/sets/{afterFirst.SetId}");

        Assert.Equal("My measurements", afterFirst.Name);
        Assert.Equal("Scan", afterFirst.Current.Source);
        Assert.True(afterFirst.Current.IsEstimate);
        Assert.Equal(96.0, afterFirst.Current.Values.ChestCm);
        Assert.Equal(172, afterFirst.Current.Values.HeightCm);
        Assert.Null(afterFirst.Current.Values.KneeCm);
        Assert.Equal(2, set!.Current.Number);
        Assert.Equal(secondScanId, set.Current.ScanId);
    }

    [Fact]
    public async Task Orders_read_and_record_through_the_contract_and_ownership_is_checked()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var stranger = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var set = await CreateAsync(customer, new CreateMeasurementSetRequest(null, Values));
        using var scope = api.Services.CreateScope();
        var sets = scope.ServiceProvider.GetRequiredService<IMeasurementSets>();

        var owned = await sets.FindOwnedVersionAsync(customer.UserId, set.Current.VersionId);
        var notOwned = await sets.FindOwnedVersionAsync(stranger.UserId, set.Current.VersionId);
        var recorded = await sets.RecordTailorVersionAsync(set.SetId, tailor.UserId, Values with { ShoulderCm = 46 }, "Shoulders let out after fitting");
        var invalid = await sets.RecordTailorVersionAsync(set.SetId, tailor.UserId, new MeasurementValuesDto(), null);
        var seenByCustomer = await customer.Http.GetFromJsonAsync<MeasurementSetResponse>($"/api/measurements/sets/{set.SetId}");

        Assert.NotNull(owned);
        Assert.Null(notOwned);
        Assert.True(recorded.IsSuccess);
        Assert.False(invalid.IsSuccess);
        Assert.Equal("Tailor", seenByCustomer!.Current.Source);
        Assert.Equal(46, seenByCustomer.Current.Values.ShoulderCm);
        Assert.Equal(82, (await sets.FindVersionAsync(set.Current.VersionId))!.Values.WaistCm);
    }

    [Fact]
    public async Task Racing_edits_never_share_a_version_number()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var set = await CreateAsync(customer, new CreateMeasurementSetRequest(null, Values));

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(i =>
            customer.Http.PostAsJsonAsync($"/api/measurements/sets/{set.SetId}/versions", new AddMeasurementVersionRequest(Values with { WaistCm = 80 + i }))));
        var after = await customer.Http.GetFromJsonAsync<MeasurementSetResponse>($"/api/measurements/sets/{set.SetId}");

        Assert.All(responses, r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }));
        Assert.Equal(1 + responses.Count(r => r.StatusCode == HttpStatusCode.Created), after!.Versions.Count);
        Assert.Equal(after.Versions.Count, after.Versions.Select(v => v.Number).Distinct().Count());
    }

    private static async Task<MeasurementSetResponse> CreateAsync(TestUserClient user, CreateMeasurementSetRequest request)
    {
        var response = await user.Http.PostAsJsonAsync("/api/measurements/sets", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MeasurementSetResponse>())!;
    }

    private async Task<string> CompleteScanAsync(TestUserClient user, double heightCm)
    {
        var created = await user.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(heightCm, null));
        var scanId = (await created.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId;
        var body = JsonSerializer.Serialize(new
        {
            scanId,
            userId = user.UserId,
            status = "Completed",
            isEstimate = true,
            method = "height-ratio",
            measurements = new { chestCm = 96.0, waistCm = 82.0, hipsCm = 98.0, shoulderCm = 44.0, sleeveCm = 61.0, neckCm = 38.0, inseamCm = 79.0 },
        });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scans/{scanId}/complete")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-TailorFit-Timestamp", timestamp);
        request.Headers.Add("X-TailorFit-Signature", HmacVerifier.ComputeSignature(timestamp, body, TailorFitApiFactory.WebhookSecret));

        var response = await api.CreateAnonymousClient().SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return scanId;
    }
}
