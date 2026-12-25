using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T33: customers can list verified riders (with safe NDPA-minimal summaries), pick a preferred rider on Delivery orders,
/// and dispatch offers to the preferred rider first with automatic fallback to nearest-online auto-dispatch.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class PreferredRiderTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Available_riders_returns_only_verified_eligible_riders_and_never_exposes_private_fields()
    {
        // A city of its own: the list is capped, and other tests leave many riders online in Lagos.
        const string city = "Epe";
        var (_, verifiedRiderId) = await TestRiders.OnlineAtAsync(api, 6.45, 3.39, city);
        var (blacklisted, blacklistedId) = await TestRiders.OnlineAtAsync(api, 6.46, 3.40, city);
        var unverified = await api.CreateClientAsync(TestRoles.Rider);
        (await unverified.Http.PutAsJsonAsync("/api/riders/me",
            new SaveRiderProfileRequest("Motorcycle", "UNV-111-AA", "LIC-UNV", new DateOnly(2030, 1, 1), city, "NG"))).EnsureSuccessStatusCode();
        var unverifiedProfile = (await unverified.Http.GetFromJsonAsync<RiderProfileResponse>("/api/riders/me"))!;

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var me = await blacklisted.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");
        (await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("Email", me!.Email, "Fraud", null))).EnsureSuccessStatusCode();

        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var raw = await customer.Http.GetAsync($"/api/riders/available?city={city}");
        Assert.Equal(HttpStatusCode.OK, raw.StatusCode);

        var body = await raw.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(body);
        var items = doc.RootElement.EnumerateArray().ToList();
        Assert.Contains(items, el => el.GetProperty("riderId").GetString() == verifiedRiderId);
        Assert.DoesNotContain(items, el => el.GetProperty("riderId").GetString() == blacklistedId);
        Assert.DoesNotContain(items, el => el.GetProperty("riderId").GetString() == unverifiedProfile.RiderId);

        // NDPA check: none of the private fields appear in the JSON payload.
        foreach (var el in items)
        {
            Assert.False(el.TryGetProperty("phoneNumber", out _));
            Assert.False(el.TryGetProperty("email", out _));
            Assert.False(el.TryGetProperty("plateNumber", out _));
            Assert.False(el.TryGetProperty("licenceNumber", out _));
            Assert.False(el.TryGetProperty("latitude", out _));
            Assert.False(el.TryGetProperty("longitude", out _));
        }
    }

    [Fact]
    public async Task Placing_order_validates_preferred_rider_and_persists_when_valid()
    {
        var (_, verifiedRiderId) = await TestRiders.OnlineAtAsync(api, 6.45, 3.39);
        var (_, design) = await PublishedDesignAsync(api, 35_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);
        var home = new OrderAddressDto("10 Admiralty Way", "Lagos", "Lagos", "NG", null, "+2348012345678", null, 6.45, 3.39);
        var fabric = home with { Line = "Fabric Market" };

        // SelfPickup rejects preferredRiderId
        var selfPickup = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, versionId, home, null, null, "SelfPickup", AcceptCancellationTerms: true, PreferredRiderId: verifiedRiderId));
        Assert.Equal(HttpStatusCode.BadRequest, selfPickup.StatusCode);

        // Unknown rider rejected
        var unknown = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, versionId, home, fabric, null, "Delivery", AcceptCancellationTerms: true, PreferredRiderId: "RDR-DOESNOTEXIST"));
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        // Verified, but from another city
        var (_, elsewhereId) = await TestRiders.OnlineAtAsync(api, 7.38, 3.95, "Ibadan");
        var elsewhere = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, versionId, home, fabric, null, "Delivery", AcceptCancellationTerms: true, PreferredRiderId: elsewhereId));
        Assert.Equal(HttpStatusCode.BadRequest, elsewhere.StatusCode);
        Assert.Contains("another city", await elsewhere.Content.ReadAsStringAsync());

        // Valid verified rider accepted and persisted
        var valid = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, versionId, home, fabric, null, "Delivery", AcceptCancellationTerms: true, PreferredRiderId: verifiedRiderId));
        Assert.Equal(HttpStatusCode.Created, valid.StatusCode);
        var detail = (await valid.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
        Assert.Equal(verifiedRiderId, detail.PreferredRiderId);
    }

    [Fact]
    public async Task Preferred_rider_is_offered_first_and_falls_back_to_nearest_on_decline()
    {
        var lat = -35.2;
        var lng = 145.2;
        var (nearest, _) = await TestRiders.OnlineAtAsync(api, lat + 0.001, lng);
        var (preferred, preferredId) = await TestRiders.OnlineAtAsync(api, lat + 0.05, lng);

        var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);
        var home = new OrderAddressDto("Home", "Lagos", "Lagos", "NG", null, "+2348012345678", null, lat, lng);
        var fabric = home with { Line = "Fabric" };

        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, versionId, home, fabric, null, "Delivery", AcceptCancellationTerms: true, PreferredRiderId: preferredId));
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var orderId = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;

        (await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Accepted", null, null))).EnsureSuccessStatusCode();
        using (var scope = api.Services.CreateScope())
        {
            var paid = await scope.ServiceProvider.GetRequiredService<IOrderWorkflow>().ApplySystemTransitionAsync(orderId, "Paid");
            Assert.True(paid.IsSuccess, paid.Error?.Message);
        }

        // Preferred rider gets the first offer even though nearest is closer.
        var prefOffers = (await preferred.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers"))!;
        var firstOffer = Assert.Single(prefOffers);
        Assert.Empty((await nearest.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers"))!);

        // When preferred declines, dispatch falls back automatically to nearest rider.
        var decline = await preferred.Http.PostAsync($"/api/riders/me/offers/{firstOffer.OfferId}/decline", null);
        Assert.Equal(HttpStatusCode.OK, decline.StatusCode);

        var fallbackOffers = (await nearest.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers"))!;
        Assert.Single(fallbackOffers);
    }
}
