using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Distance-based delivery (T20a): road distance from the tailor through the maps provider, the most specific tariff,
/// express and long-distance surcharges, the refundable extras buffer, self-pickup, and the snapshot on the order.
/// Each test uses its own city and coordinates so tariffs and routes never overlap between tests.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class DeliveryPricingTests(TailorFitApiFactory api)
{
    private static (string City, double Lat, double Lng) NewPlace()
    {
        var n = Random.Shared.Next(1, 900_000);
        return ($"Zone{Guid.NewGuid():N}"[..16], 7 + n / 1_000_000.0, 4 + n / 1_000_000.0);
    }

    private static OrderAddressDto At(string city, double? lat, double? lng, string line = "12 Admiralty Way") =>
        new(line, city, "Lagos", "NG", null, "+2348012345678", "Blue gate", lat, lng);

    private static OrderAddressDto Fabric(string city, double? lat, double? lng) => At(city, lat, lng, "Fabric market");

    [Fact]
    public async Task Delivery_is_priced_by_road_distance_with_the_city_tariff_and_kept_on_the_order()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (city, lat, lng) = NewPlace();
        await CreateTariffAsync(admin, Tariff("NG", city, baseFee: 400_00, perKm: 100_00, handling: 50_00, express: 250_00,
            longFromKm: 20, longFee: 500_00, extras: 1_500_00));
        api.Routes.SetRoute(lat, lng, 21_500, 2_400);

        var (_, design) = await PublishedDesignAsync(api, 50_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), At(city, lat, lng), Fabric(city, lat, lng), null, "Delivery", Express: true, AcceptCancellationTerms: true);

        var placed = await PlaceAsync(customer, request);
        var trips = placed.Charges!.Delivery!.Trips;
        // Fabric run to the tailor over the default 12 km route, never express: ₦400 + 12 km × ₦100 + ₦50 handling = ₦1,650
        Assert.Equal(new OrderDeliveryTripResponse("MaterialPickup", 12_000, 1_800, 400_00, 1_200_00, 50_00, 0, 0, 1_650_00), trips[0]);
        // Garment run: ₦400 + 21.5 km × ₦100 + ₦50 handling + ₦250 express + ₦500 past 20 km = ₦3,350
        Assert.Equal(new OrderDeliveryTripResponse("Delivery", 21_500, 2_400, 400_00, 2_150_00, 50_00, 250_00, 500_00, 3_350_00), trips[1]);
        Assert.Equal(1_650_00 + 3_350_00, placed.Charges.Lines.Single(l => l.Kind == "Delivery").AmountMinor);
        Assert.Equal(1_500_00, placed.Charges.Delivery.ExtrasBufferMinor);
        Assert.Contains("refunded", placed.Charges.Delivery.ExtrasPolicy);
        Assert.Equal(50_000_00 + 1_650_00 + 3_350_00 + 1_500_00, placed.Charges.TotalMinor);
        Assert.Equal("Delivery", placed.DeliveryMethod);
        Assert.Equal(lat, placed.DeliveryAddress!.Latitude);

        // Only coordinates go to the maps provider: never the street, phone number or directions.
        Assert.All(api.Routes.Bodies, body => Assert.DoesNotContain("Admiralty", body));
        Assert.All(api.Routes.Bodies, body => Assert.DoesNotContain("2348012345678", body));

        // New rates apply to new checkouts, never to the placed order.
        await CreateTariffAsync(admin, Tariff("NG", city, baseFee: 900_00));
        Assert.NotEqual(placed.Charges.TotalMinor, (await QuoteAsync(customer, request)).TotalMinor);
        var later = await customer.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Equivalent(placed.Charges, later!.Charges, strict: true);
    }

    [Fact]
    public async Task A_fabric_pickup_is_its_own_trip_and_never_express()
    {
        var (city, lat, lng) = NewPlace();
        var (_, design) = await PublishedDesignAsync(api, 40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        api.Routes.SetRoute(lat, lng, 10_000);

        var quote = await QuoteAsync(customer, new PlaceOrderRequest(
            design.DesignId, null, At(city, lat, lng), At(city, lat, lng, "Fabric market"), null, null, Express: true, AcceptCancellationTerms: true));

        Assert.Equal(["MaterialPickup", "Delivery"], quote.Delivery!.Trips.Select(t => t.Kind));
        Assert.Equal(0, quote.Delivery.Trips[0].ExpressMinor);
        Assert.Equal(300_00, quote.Delivery.Trips[1].ExpressMinor);
        Assert.Equal(2, quote.DeliveryLegs);
        // Global placeholder tariff: fabric 12 km (default route to the tailor) = ₦2,300; delivery 10 km + express = ₦2,300.
        Assert.Equal(2_300_00 + 2_300_00, quote.Delivery.TotalMinor);
    }

    [Fact]
    public async Task Customers_can_collect_from_the_tailor_with_no_delivery_fee_or_buffer()
    {
        var (city, _, _) = NewPlace();
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);

        var placed = await PlaceAsync(customer, new PlaceOrderRequest(design.DesignId, versionId, At(city, null, null), null, null, "selfpickup", AcceptCancellationTerms: true));
        Assert.Equal(["Garment"], placed.Charges!.Lines.Select(l => l.Kind));
        Assert.Equal(30_000_00, placed.Charges.TotalMinor);
        var delivery = placed.Charges.Delivery!;
        Assert.Equal(("SelfPickup", false, 0L, 0L, (string?)null), (delivery.Method, delivery.Express, delivery.TotalMinor, delivery.ExtrasBufferMinor, delivery.ExtrasPolicy));
        Assert.Empty(delivery.Trips);
        Assert.Equal("SelfPickup", placed.DeliveryMethod);

        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, null, null), At(city, null, null), null, "SelfPickup", AcceptCancellationTerms: true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, null, null), null, null, "SelfPickup", Express: true, AcceptCancellationTerms: true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, null, null), null, null, "Drone", AcceptCancellationTerms: true))).StatusCode);
    }

    [Fact]
    public async Task Delivery_needs_a_map_pin_and_a_road_route()
    {
        var (city, lat, lng) = NewPlace();
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);

        var fabric = Fabric(city, lat + 0.01, lng + 0.01);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, null, null), fabric, null, AcceptCancellationTerms: true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, lat, null), fabric, null, AcceptCancellationTerms: true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, 91, lng), fabric, null, AcceptCancellationTerms: true))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, lat, lng), Fabric(city, null, null), null, AcceptCancellationTerms: true))).StatusCode);

        api.Routes.NoRouteTo(lat, lng);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, versionId, At(city, lat, lng), fabric, null, AcceptCancellationTerms: true))).StatusCode);
    }

    [Fact]
    public async Task Every_delivery_order_includes_the_fabric_run()
    {
        var (city, lat, lng) = NewPlace();
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var response = await PostAsync(customer, new PlaceOrderRequest(
            design.DesignId, await MeasurementVersionAsync(customer), At(city, lat, lng), null, null, "Delivery", AcceptCancellationTerms: true));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("fabric run", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.PostAsJsonAsync("/api/orders/quote",
            new PlaceOrderRequest(design.DesignId, null, At(city, lat, lng), null, null, AcceptCancellationTerms: true))).StatusCode);
    }

    [Fact]
    public async Task A_customer_override_can_make_delivery_free_but_the_buffer_is_still_held()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (city, lat, lng) = NewPlace();
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var rule = await admin.Http.PostAsJsonAsync("/api/admin/pricing/rules",
            new CreatePricingRuleRequest("Customer", customer.UserId, null, 0, null, null, "Free delivery promo"));
        Assert.Equal(HttpStatusCode.Created, rule.StatusCode);

        var quote = await QuoteAsync(customer, new PlaceOrderRequest(design.DesignId, null, At(city, lat, lng), Fabric(city, lat, lng), null, AcceptCancellationTerms: true));
        Assert.Equal(0, quote.Delivery!.TotalMinor);
        Assert.DoesNotContain(quote.Lines, l => l.Kind == "Delivery");
        Assert.Equal(30_000_00 + 2_000_00, quote.TotalMinor);
    }

    [Fact]
    public async Task Admins_can_turn_the_extras_buffer_off_and_on_for_new_checkouts()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (city, lat, lng) = NewPlace();
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), At(city, lat, lng), Fabric(city, lat, lng), null, AcceptCancellationTerms: true);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync(
            "/api/admin/pricing/delivery-settings", new UpdateDeliverySettingsRequest(false, " "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync(
            "/api/admin/pricing/delivery-settings", new UpdateDeliverySettingsRequest(null, "Missing value"))).StatusCode);

        OrderDetailResponse placedWhileOff;
        try
        {
            var off = await SetBufferAsync(admin, false, "Launch promotion");
            Assert.Equal((false, admin.UserId, "Launch promotion"), (off.ExtrasBufferEnabled, off.UpdatedByUserId, off.Reason));

            placedWhileOff = await PlaceAsync(customer, request);
            Assert.DoesNotContain(placedWhileOff.Charges!.Lines, l => l.Kind == "DeliveryExtras");
            Assert.Equal((0L, (string?)null), (placedWhileOff.Charges.Delivery!.ExtrasBufferMinor, placedWhileOff.Charges.Delivery.ExtrasPolicy));
            Assert.Equal(30_000_00 + 2 * 2_300_00, placedWhileOff.Charges.TotalMinor);
        }
        finally
        {
            await SetBufferAsync(admin, true, "Promotion over");
        }

        Assert.Contains((await QuoteAsync(customer, request)).Lines, l => l.Kind == "DeliveryExtras");
        var later = await customer.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placedWhileOff.OrderId}");
        Assert.Equivalent(placedWhileOff.Charges, later!.Charges, strict: true);
        Assert.True((await admin.Http.GetFromJsonAsync<DeliverySettingsResponse>("/api/admin/pricing/delivery-settings"))!.ExtrasBufferEnabled);
    }

    private static async Task<DeliverySettingsResponse> SetBufferAsync(TestUserClient admin, bool enabled, string reason)
    {
        var response = await admin.Http.PutAsJsonAsync("/api/admin/pricing/delivery-settings", new UpdateDeliverySettingsRequest(enabled, reason));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DeliverySettingsResponse>())!;
    }

    [Fact]
    public async Task Admins_add_list_and_retire_tariffs_and_bad_ones_are_refused()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (city, _, _) = NewPlace();

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/pricing/delivery-tariffs",
            Tariff("Nigeria", city))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/pricing/delivery-tariffs",
            Tariff("NG", city) with { EffectiveFromUtc = DateTimeOffset.UtcNow.AddDays(-1) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/pricing/delivery-tariffs",
            Tariff("NG", city, perKm: -1))).StatusCode);

        var tariff = await CreateTariffAsync(admin, Tariff("ng", city));
        Assert.Equal(("City", "NG", city), (tariff.Scope, tariff.CountryCode, tariff.City));

        var retire = await admin.Http.PostAsJsonAsync($"/api/admin/pricing/delivery-tariffs/{tariff.TariffId}/retire", new RetireDeliveryTariffRequest("Zone merged"));
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync(
            $"/api/admin/pricing/delivery-tariffs/{tariff.TariffId}/retire", new RetireDeliveryTariffRequest("Again"))).StatusCode);

        var all = await admin.Http.GetFromJsonAsync<PagedResponse<DeliveryTariffResponse>>("/api/admin/pricing/delivery-tariffs?pageSize=50");
        var global = all!.Items.First(t => t.Scope == "Global");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync(
            $"/api/admin/pricing/delivery-tariffs/{global.TariffId}/retire", new RetireDeliveryTariffRequest("No"))).StatusCode);
    }

    private static CreateDeliveryTariffRequest Tariff(
        string? country, string? city, long baseFee = 500_00, long perKm = 150_00, long handling = 0, long express = 300_00,
        int? longFromKm = null, long longFee = 0, long extras = 2_000_00) =>
        new(country, city, "NGN", baseFee, perKm, handling, express, longFromKm, longFee, extras, null, "Test rates");

    private static async Task<DeliveryTariffResponse> CreateTariffAsync(TestUserClient admin, CreateDeliveryTariffRequest request)
    {
        var response = await admin.Http.PostAsJsonAsync("/api/admin/pricing/delivery-tariffs", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DeliveryTariffResponse>())!;
    }

    private static Task<HttpResponseMessage> PostAsync(TestUserClient customer, PlaceOrderRequest request) =>
        customer.Http.PostAsJsonAsync("/api/orders", request with { AcceptCancellationTerms = true });

    private static async Task<OrderChargesResponse> QuoteAsync(TestUserClient customer, PlaceOrderRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/orders/quote", request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderChargesResponse>())!;
    }

    private static async Task<OrderDetailResponse> PlaceAsync(TestUserClient customer, PlaceOrderRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/orders", request with { AcceptCancellationTerms = true });
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
    }
}
