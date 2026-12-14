using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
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
    public async Task Child_scan_request_accepts_height_down_to_60_cm_and_targets_family_profile()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await customer.GrantBodyScanConsentAsync();

        var tooShort = await customer.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(55, null));
        Assert.Equal(HttpStatusCode.BadRequest, tooShort.StatusCode);

        var childScan = await customer.Http.PostAsJsonAsync(
            "/api/scans",
            new CreateScanRequest(85, 14, TargetName: "Tobi", TargetRelationship: "Child"));
        Assert.Equal(HttpStatusCode.Created, childScan.StatusCode);
    }
}
