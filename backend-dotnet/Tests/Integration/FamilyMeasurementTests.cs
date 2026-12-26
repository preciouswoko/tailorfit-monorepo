using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Orders.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T34: family measurement profiles (Self, Spouse, Child, Parent, Other), profile updates via PATCH,
/// and per-person attribution on orders so tailors and customers see who the garment is for.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class FamilyMeasurementTests(TailorFitApiFactory api)
{
    private static readonly MeasurementValuesDto Values = new(ChestCm: 92, WaistCm: 76, HipsCm: 98, HeightCm: 166);

    [Fact]
    public async Task Customer_creates_and_renames_family_profiles_and_places_order_for_spouse()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var spouseResp = await customer.Http.PostAsJsonAsync(
            "/api/measurements/sets",
            new CreateMeasurementSetRequest("Ada", Values, "Prefers relaxed waist", "Spouse"));
        Assert.Equal(HttpStatusCode.Created, spouseResp.StatusCode);
        var spouse = (await spouseResp.Content.ReadFromJsonAsync<MeasurementSetResponse>())!;
        Assert.Equal(("Ada", "Spouse"), (spouse.Name, spouse.Relationship));

        var patchResp = await customer.Http.PatchAsJsonAsync(
            $"/api/measurements/sets/{spouse.SetId}",
            new UpdateMeasurementSetRequest("Adaeze", "Spouse"));
        Assert.Equal(HttpStatusCode.OK, patchResp.StatusCode);
        var updated = (await patchResp.Content.ReadFromJsonAsync<MeasurementSetResponse>())!;
        Assert.Equal(("Adaeze", "Spouse"), (updated.Name, updated.Relationship));

        // Ordering with spouse's measurement version surfaces setName and relationship on OrderDetail.
        var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);
        var home = new OrderAddressDto("10 Admiralty Way", "Lagos", "Lagos", "NG", null, "+2348012345678", null, 6.45, 3.39);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, updated.Current.VersionId, home, null, null, "SelfPickup", AcceptCancellationTerms: true));
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var customerView = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
        Assert.Equal(("Adaeze", "Spouse"), (customerView.Measurements!.SetName, customerView.Measurements.Relationship));

        var tailorView = (await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{customerView.OrderId}"))!;
        Assert.Equal(("Adaeze", "Spouse"), (tailorView.Measurements!.SetName, tailorView.Measurements.Relationship));
    }

    [Fact]
    public async Task Gender_is_kept_on_a_profile_and_shown_to_the_tailor()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);

        var child = await CreateSetAsync(customer, new CreateMeasurementSetRequest("Tobi", Values, null, "Child", "male"));
        Assert.Equal("Male", child.Gender);
        Assert.Equal("Male", (await TailorViewAsync(customer, tailor, design.DesignId, child)).Measurements!.Gender);

        var parent = await CreateSetAsync(customer, new CreateMeasurementSetRequest("Mum", Values, null, "Parent"));
        Assert.Null(parent.Gender);
        var patched = await customer.Http.PatchAsJsonAsync(
            $"/api/measurements/sets/{parent.SetId}", new UpdateMeasurementSetRequest(Gender: "Female"));
        var updated = (await patched.Content.ReadFromJsonAsync<MeasurementSetResponse>())!;
        Assert.Equal(("Mum", "Parent", "Female"), (updated.Name, updated.Relationship, updated.Gender));

        foreach (var bad in new[] { "Unknown", "" })
        {
            var refused = await customer.Http.PatchAsJsonAsync(
                $"/api/measurements/sets/{parent.SetId}", new UpdateMeasurementSetRequest(Gender: bad));
            Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        }
    }

    [Fact]
    public async Task Only_the_customers_own_profile_falls_back_to_the_gender_on_their_account()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);
        var self = await CreateSetAsync(customer, new CreateMeasurementSetRequest(null, Values));
        var spouse = await CreateSetAsync(customer, new CreateMeasurementSetRequest(null, Values, null, "Spouse"));

        var profile = await customer.Http.PatchAsJsonAsync("/api/users/me", new { gender = "Female" });
        Assert.Equal(HttpStatusCode.OK, profile.StatusCode);

        Assert.Equal("Female", (await TailorViewAsync(customer, tailor, design.DesignId, self)).Measurements!.Gender);
        Assert.Null((await TailorViewAsync(customer, tailor, design.DesignId, spouse)).Measurements!.Gender);
    }

    private static async Task<MeasurementSetResponse> CreateSetAsync(TestUserClient customer, CreateMeasurementSetRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/measurements/sets", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MeasurementSetResponse>())!;
    }

    private static async Task<OrderDetailResponse> TailorViewAsync(
        TestUserClient customer, TestUserClient tailor, string designId, MeasurementSetResponse set)
    {
        var home = new OrderAddressDto("10 Admiralty Way", "Lagos", "Lagos", "NG", null, "+2348012345678", null, 6.45, 3.39);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            designId, set.Current.VersionId, home, null, null, "SelfPickup", AcceptCancellationTerms: true));
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var order = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
        return (await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{order.OrderId}"))!;
    }

    [Fact]
    public async Task Child_scan_request_accepts_height_down_to_60_cm_and_targets_family_profile()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await customer.GrantBodyScanConsentAsync();

        var tooShort = await customer.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(55, null));
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);

        var childScan = await customer.Http.PostAsJsonAsync(
            "/api/scans",
            new CreateScanRequest(85, 14, TargetName: "Tobi", TargetRelationship: "Child", TargetGender: "Male"));
        Assert.Equal(HttpStatusCode.Created, childScan.StatusCode);

        var badGender = await customer.Http.PostAsJsonAsync(
            "/api/scans",
            new CreateScanRequest(85, 14, TargetName: "Tobi", TargetRelationship: "Child", TargetGender: "Boy"));
        Assert.Equal(HttpStatusCode.BadRequest, badGender.StatusCode);
    }

    [Fact]
    public async Task A_childs_scan_ignores_the_weight_because_the_formula_comes_from_adults()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await customer.GrantBodyScanConsentAsync();
        var child = await CreateSetAsync(customer, new CreateMeasurementSetRequest("Tobi", Values, null, "Child"));

        Assert.Null(await ScanWeightAsync(customer, new CreateScanRequest(150, 40, TargetName: "Ada", TargetRelationship: "Child")));
        Assert.Null(await ScanWeightAsync(customer, new CreateScanRequest(150, 40, TargetSetId: child.SetId)));
    }

    [Fact]
    public async Task An_adults_scan_keeps_the_weight()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await customer.GrantBodyScanConsentAsync();

        Assert.Equal(40, await ScanWeightAsync(customer, new CreateScanRequest(150, 40)));
    }

    private async Task<double?> ScanWeightAsync(TestUserClient customer, CreateScanRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/scans", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var scanId = (await response.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId;
        using var scope = api.Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IScanRepository>().FindOwnedAsync(scanId, customer.UserId))!.WeightKg;
    }
}
