using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Placing orders from designs, what each role sees, and each role's order lists (T15).</summary>
[Collection(IntegrationCollection.Name)]
public class PlaceOrderTests(TailorFitApiFactory api)
{
    private static readonly OrderAddressDto Home = new("12 Admiralty Way", "Lekki", "Lagos", "ng", null, "+234 801 234 5678", "Blue gate", 6.4474, 3.4720);
    private static readonly OrderAddressDto Fabric = Home with { Line = "Fabric market, Balogun" };

    [Fact]
    public async Task A_customer_orders_a_design_and_the_tailor_is_told()
    {
        var (tailor, design) = await PublishedDesignAsync(85_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);

        var placed = await PlaceAsync(customer, new(design.DesignId, versionId, Home, Fabric, "Slightly loose sleeves"));

        Assert.Equal("Placed", placed.Status);
        Assert.Equal("InProgress", placed.Group);
        Assert.Equal(design.Title, placed.Title);
        Assert.Equal(85_000_00, placed.PriceMinor);
        Assert.True(placed.RequiresMaterialPickup);   // every delivery order includes the fabric run
        Assert.Equal("NG", placed.DeliveryAddress!.CountryCode);
        Assert.Equal("+2348012345678", placed.DeliveryAddress.PhoneNumber);
        Assert.Equal(versionId, placed.Measurements!.VersionId);
        Assert.Equal(96.5, placed.Measurements.Values.ChestCm);

        var inbox = await tailor.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(inbox!, n => n.Title == "New order" && n.Body.Contains(design.Title));
    }

    [Fact]
    public async Task Lengths_are_picked_as_a_style_and_worked_out_from_a_scan()
    {
        var (tailor, design) = await PublishedDesignAsync(40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var typed = await PlaceAsync(customer, new(design.DesignId, await MeasurementVersionAsync(customer), Home, Fabric, null, TopHem: "knee"));
        Assert.Equal(new OrderLengthsResponse("Knee", null, null, null), typed.Lengths);

        var scanned = await api.CreateClientAsync(TestRoles.Customer);
        await scanned.GrantBodyScanConsentAsync();
        await ScanConsistencyTests.CompletedScanAsync(api, scanned, ScanConsistencyTests.Body);
        var sets = await scanned.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets");
        var placed = await PlaceAsync(scanned, new(
            design.DesignId, sets!.Single().Current.VersionId, Home, Fabric, null, TopHem: "Knee", TrouserHem: "Ankle"));

        var seen = await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Equal(new OrderLengthsResponse("Knee", 100, "Ankle", 99.3), seen!.Lengths);   // knee 49.0 cm and ankle 6.7 cm high at 172 cm
    }

    [Fact]
    public async Task Lengths_outside_the_choices_are_refused_and_no_choice_means_as_in_the_design()
    {
        var (_, design) = await PublishedDesignAsync(40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), Home, Fabric, null);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, request with { TopHem = "3" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, request with { TrouserHem = "Waist" })).StatusCode);
        Assert.Null((await PlaceAsync(customer, request)).Lengths);
    }

    [Fact]
    public async Task The_customer_must_accept_that_the_order_cant_be_cancelled_once_the_tailor_has_the_fabric()
    {
        var (_, design) = await PublishedDesignAsync(40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), Home, Fabric, null);

        var refused = await customer.Http.PostAsJsonAsync("/api/orders", request);
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("I accept", await refused.Content.ReadAsStringAsync());

        var placed = await PlaceAsync(customer, request);
        Assert.NotNull(placed.CancellationTermsAcceptedAtUtc);
    }

    [Fact]
    public async Task Later_design_edits_never_change_a_placed_order()
    {
        var (tailor, design) = await PublishedDesignAsync(50_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var placed = await PlaceAsync(customer, new(design.DesignId, await MeasurementVersionAsync(customer), Home, Fabric, null));

        var edit = await tailor.Http.PutAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}",
            new SaveDesignRequest("Renamed", "New text", "Kaftan", 99_000_00, 5, true));
        Assert.Equal(HttpStatusCode.OK, edit.StatusCode);

        var order = await customer.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Equal(design.Title, order!.Title);
        Assert.Equal(50_000_00, order.PriceMinor);
    }

    [Fact]
    public async Task The_tailor_keeps_seeing_the_photos_the_customer_picked()
    {
        var (tailor, design) = await PublishedDesignAsync(50_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var picked = Assert.Single(design.Photos);
        var placed = await PlaceAsync(customer, new(design.DesignId, await MeasurementVersionAsync(customer), Home, Fabric, null));
        Assert.Equal([picked.Url!], placed.DesignPhotoUrls!);

        // The tailor swaps the design's photo. The order keeps the old one, and its file isn't deleted.
        var added = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/jpeg"));
        var spare = (await added.Content.ReadFromJsonAsync<PhotoUploadResponse>())!;
        var removed = await tailor.Http.DeleteAsync($"/api/tailors/me/designs/{design.DesignId}/photos/{picked.PhotoId}");
        Assert.True(removed.IsSuccessStatusCode);

        var asTailor = await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Equal([picked.Url!], asTailor!.DesignPhotoUrls!);
        Assert.DoesNotContain(api.Storage.DeletedKeys, k => k.Contains(picked.PhotoId));

        // A photo no order shows still loses its file.
        Assert.True((await tailor.Http.DeleteAsync($"/api/tailors/me/designs/{design.DesignId}/photos/{spare.PhotoId}")).IsSuccessStatusCode);
        Assert.Contains(api.Storage.DeletedKeys, k => k.Contains(spare.PhotoId));
    }

    [Fact]
    public async Task Orders_need_an_orderable_design_the_customers_own_measurements_and_a_valid_address()
    {
        var (tailor, design) = await PublishedDesignAsync(40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var other = await api.CreateClientAsync(TestRoles.Customer);
        var mine = await MeasurementVersionAsync(customer);
        var theirs = await MeasurementVersionAsync(other);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new("DSN-NOPE", mine, Home, Fabric, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new(design.DesignId, theirs, Home, Fabric, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new(design.DesignId, mine, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new(design.DesignId, mine, Home with { PhoneNumber = "0801234" }, Fabric, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new(design.DesignId, mine, Home with { CountryCode = "Nigeria" }, Fabric, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new(design.DesignId, mine, Home, Fabric, new string('x', 1001)))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PostAsync($"/api/tailors/me/designs/{design.DesignId}/unpublish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new(design.DesignId, mine, Home, Fabric, null))).StatusCode);

        var list = await customer.Http.GetFromJsonAsync<PagedResponse<OrderSummaryResponse>>("/api/orders/me");
        Assert.Equal(0, list!.Total);
    }

    [Fact]
    public async Task Each_party_sees_only_what_they_need()
    {
        var (tailor, design) = await PublishedDesignAsync(60_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        var placed = await PlaceAsync(customer, new(design.DesignId, await MeasurementVersionAsync(customer), Home, Home with { Line = "Fabric shop" }, "Notes"));
        Assert.True(placed.RequiresMaterialPickup);

        using (var scope = api.Services.CreateScope())
            Assert.True((await scope.ServiceProvider.GetRequiredService<IOrderWorkflow>().AddRiderAsync(placed.OrderId, rider.UserId)).IsSuccess);

        var asTailor = await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.NotNull(asTailor!.Measurements);
        Assert.Equal("Notes", asTailor.Notes);
        Assert.Null(asTailor.DeliveryAddress);
        Assert.Null(asTailor.MaterialPickupAddress);
        Assert.Equal(["Accepted", "Cancelled"], asTailor.NextActions.Order());

        var asRider = await rider.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Null(asRider!.Measurements);
        Assert.Null(asRider.Notes);
        Assert.Null(asRider.DesignPhotoUrls);
        Assert.Equal("Fabric shop", asRider.MaterialPickupAddress!.Line);
        Assert.NotNull(asRider.DeliveryAddress);

        var stranger = await api.CreateClientAsync(TestRoles.Tailor);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.GetAsync($"/api/orders/{placed.OrderId}")).StatusCode);
    }

    [Fact]
    public async Task A_tailor_declines_with_a_reason_and_the_customer_hears_it()
    {
        var (tailor, design) = await PublishedDesignAsync(30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var placed = await PlaceAsync(customer, new(design.DesignId, await MeasurementVersionAsync(customer), Home, Fabric, null));

        var noReason = await tailor.Http.PostAsJsonAsync($"/api/orders/{placed.OrderId}/transitions", new OrderTransitionRequest("Cancelled", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        var declined = await tailor.Http.PostAsJsonAsync($"/api/orders/{placed.OrderId}/transitions", new OrderTransitionRequest("Cancelled", "Fully booked this month", null));
        Assert.Equal(HttpStatusCode.OK, declined.StatusCode);

        var inbox = await customer.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(inbox!, n => n.Title == "Order declined" && n.Body.Contains("Fully booked this month"));
    }

    [Fact]
    public async Task Each_role_lists_its_own_orders_by_group()
    {
        var (tailor, design) = await PublishedDesignAsync(20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);
        var first = await PlaceAsync(customer, new(design.DesignId, versionId, Home, Fabric, null));
        var second = await PlaceAsync(customer, new(design.DesignId, versionId, Home, Fabric, null));
        await tailor.Http.PostAsJsonAsync($"/api/orders/{first.OrderId}/transitions", new OrderTransitionRequest("Cancelled", "No fabric", null));

        var all = await ListAsync(customer, "");
        Assert.Equal([second.OrderId, first.OrderId], all.Items.Select(o => o.OrderId));
        Assert.Equal(second.OrderId, Assert.Single((await ListAsync(customer, "?group=inProgress")).Items).OrderId);
        Assert.Equal(first.OrderId, Assert.Single((await ListAsync(customer, "?group=Cancelled")).Items).OrderId);
        Assert.Empty((await ListAsync(customer, "?group=Completed")).Items);
        Assert.Equal(2, (await ListAsync(tailor, "")).Total);
        Assert.Equal(0, (await ListAsync(await api.CreateClientAsync(TestRoles.Rider), "")).Total);

        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.GetAsync("/api/orders/me?group=Lost")).StatusCode);
        var paged = await ListAsync(customer, "?pageSize=1&page=2");
        Assert.Equal(first.OrderId, Assert.Single(paged.Items).OrderId);
        Assert.Equal(2, paged.Total);
    }

    [Fact]
    public async Task A_customer_can_have_only_twenty_orders_waiting()
    {
        var (_, design) = await PublishedDesignAsync(10_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);

        for (var i = 0; i < 20; i++) await PlaceAsync(customer, new(design.DesignId, versionId, Home, Fabric, null));
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(customer, new(design.DesignId, versionId, Home, Fabric, null))).StatusCode);
    }

    private async Task<(TestUserClient Tailor, DesignResponse Design)> PublishedDesignAsync(long priceMinor)
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var saved = await tailor.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            "Order Atelier", "Bespoke wear.", new TailorAddressDto("3 Marina", $"City{Guid.NewGuid():N}"[..20], "Lagos", "NG", "101001"), 6.45, 3.39, "Standard", 7));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var profile = await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");
        foreach (var type in new[] { "GovernmentId", "Portfolio" })
        {
            var kyc = await tailor.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents", new KycUploadRequest(type, "application/pdf"));
            api.Storage.CompleteUpload((await kyc.Content.ReadFromJsonAsync<KycUploadResponse>())!.UploadUrl);
        }
        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null)).StatusCode);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsync($"/api/admin/tailors/{profile!.TailorId}/verify", null)).StatusCode);

        var created = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs", new SaveDesignRequest("Wedding agbada", "Three-piece.", "Agbada", priceMinor, 10, true));
        var design = (await created.Content.ReadFromJsonAsync<DesignResponse>())!;
        var photo = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/jpeg"));
        api.Storage.CompleteUpload((await photo.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.UploadUrl);
        var published = await tailor.Http.PostAsync($"/api/tailors/me/designs/{design.DesignId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        return (tailor, (await published.Content.ReadFromJsonAsync<DesignResponse>())!);
    }

    private static async Task<string> MeasurementVersionAsync(TestUserClient customer)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/measurements/sets",
            new CreateMeasurementSetRequest("Me", new MeasurementValuesDto(ChestCm: 96.5, WaistCm: 82, HipsCm: 98, HeightCm: 178)));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<MeasurementSetResponse>())!.Current.VersionId;
    }

    private static Task<HttpResponseMessage> PostAsync(TestUserClient customer, PlaceOrderRequest request) =>
        customer.Http.PostAsJsonAsync("/api/orders", request with { AcceptCancellationTerms = true });

    private static async Task<OrderDetailResponse> PlaceAsync(TestUserClient customer, PlaceOrderRequest request)
    {
        var response = await PostAsync(customer, request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        Assert.NotNull(response.Headers.Location);
        return (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
    }

    private static async Task<PagedResponse<OrderSummaryResponse>> ListAsync(TestUserClient who, string query) =>
        (await who.Http.GetFromJsonAsync<PagedResponse<OrderSummaryResponse>>($"/api/orders/me{query}"))!;
}
