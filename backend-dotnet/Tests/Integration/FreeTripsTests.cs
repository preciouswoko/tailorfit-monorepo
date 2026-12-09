using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Free delivery trips to bring customers on: admins give a customer trips, or every customer gets some each month.
/// A free trip costs the customer nothing, is taken with the order and comes back if the order is cancelled.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class FreeTripsTests(TailorFitApiFactory api)
{
    // Seeded global tariff over the fake 12 km route.
    private const long TripFee = 2_300_00;

    private static OrderAddressDto At(string line) =>
        new(line, "Freetown", "Lagos", "NG", null, "+2348012345678", null, 6.5, 3.4);

    [Fact]
    public async Task Granted_trips_make_delivery_free_are_used_by_an_order_and_come_back_when_it_is_cancelled()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), At("Home"), At("Fabric market"), null, AcceptCancellationTerms: true);

        var grant = await GrantAsync(admin, new GrantFreeTripsRequest(customer.UserId, 3, "Welcome offer", null));
        Assert.Equal((customer.UserId, 3, 3, admin.UserId), (grant.CustomerUserId, grant.Trips, grant.Remaining, grant.GrantedByUserId));
        Assert.Contains((await customer.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!,
            n => n.Title == "Free delivery on us");
        Assert.Equal(3, (await BalanceAsync(customer)).GrantedLeft);

        var quote = await QuoteAsync(customer, request);
        Assert.Equal(0, quote.Delivery!.TotalMinor);
        Assert.All(quote.Delivery.Trips, t => Assert.Equal(("Grant", 0L), (t.FreeTrip, t.TotalMinor)));
        Assert.DoesNotContain(quote.Lines, l => l.Kind == "Delivery");

        var placed = await PlaceAsync(customer, request);
        Assert.Equal(0, placed.Charges!.Delivery!.TotalMinor);
        Assert.Equal(1, (await BalanceAsync(customer)).TotalLeft);

        // One free trip left: the fabric run is free and the delivery is charged.
        var next = await QuoteAsync(customer, request);
        Assert.Equal(
            [("MaterialPickup", "Grant", 0L), ("Delivery", (string?)null, TripFee)],
            next.Delivery!.Trips.Select(t => (t.Kind, t.FreeTrip, t.TotalMinor)).ToList());

        var cancel = await admin.Http.PostAsJsonAsync($"/api/orders/{placed.OrderId}/transitions",
            new OrderTransitionRequest("Cancelled", "Customer changed their mind", null));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Equal(3, (await BalanceAsync(customer)).TotalLeft);
    }

    [Fact]
    public async Task Every_customer_gets_the_monthly_free_trips_admins_set()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), At("Home"), At("Fabric market"), null, AcceptCancellationTerms: true);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync("/api/admin/pricing/delivery-settings",
            new UpdateDeliverySettingsRequest(null, "Too many", 11))).StatusCode);
        try
        {
            var set = await SetMonthlyAsync(admin, 1, "Launch month");
            Assert.Equal((1, true), (set.FreeTripsPerMonth, set.ExtrasBufferEnabled));

            var balance = await BalanceAsync(customer);
            Assert.Equal((1, 0, 1), (balance.MonthlyAllowance, balance.MonthlyUsed, balance.MonthlyLeft));

            var placed = await PlaceAsync(customer, request);
            Assert.Equal(
                [("MaterialPickup", "Monthly", 0L), ("Delivery", (string?)null, TripFee)],
                placed.Charges!.Delivery!.Trips.Select(t => (t.Kind, t.FreeTrip, t.TotalMinor)).ToList());
            Assert.Equal((1, 0), ((await BalanceAsync(customer)).MonthlyUsed, (await BalanceAsync(customer)).MonthlyLeft));
            Assert.All((await QuoteAsync(customer, request)).Delivery!.Trips, t => Assert.Null(t.FreeTrip));
        }
        finally
        {
            await SetMonthlyAsync(admin, 0, "Launch month over");
        }
        Assert.Equal(0, (await BalanceAsync(customer)).MonthlyLeft);
    }

    [Fact]
    public async Task Admins_can_revoke_a_grant_and_bad_grants_are_refused()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);

        async Task<HttpStatusCode> Grant(GrantFreeTripsRequest r) => (await admin.Http.PostAsJsonAsync("/api/admin/pricing/free-trips", r)).StatusCode;
        Assert.Equal(HttpStatusCode.BadRequest, await Grant(new(tailor.UserId, 2, "Not a customer", null)));
        Assert.Equal(HttpStatusCode.BadRequest, await Grant(new(customer.UserId, 0, "None", null)));
        Assert.Equal(HttpStatusCode.BadRequest, await Grant(new(customer.UserId, FreeTripMaxTrips + 1, "Too many", null)));
        Assert.Equal(HttpStatusCode.BadRequest, await Grant(new(customer.UserId, 2, " ", null)));
        Assert.Equal(HttpStatusCode.BadRequest, await Grant(new(customer.UserId, 2, "Past", DateTimeOffset.UtcNow.AddDays(-1))));

        var grant = await GrantAsync(admin, new GrantFreeTripsRequest(customer.UserId, 2, "Apology for a late delivery", DateTimeOffset.UtcNow.AddDays(30)));
        var listed = await admin.Http.GetFromJsonAsync<PagedResponse<FreeTripGrantResponse>>($"/api/admin/pricing/free-trips?customerUserId={customer.UserId}");
        Assert.Equal(grant.GrantId, Assert.Single(listed!.Items).GrantId);

        var revoke = await admin.Http.PostAsJsonAsync($"/api/admin/pricing/free-trips/{grant.GrantId}/revoke", new RevokeFreeTripGrantRequest("Given by mistake"));
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        var revoked = (await revoke.Content.ReadFromJsonAsync<FreeTripGrantResponse>())!;
        Assert.Equal((admin.UserId, "Given by mistake"), (revoked.RevokedByUserId, revoked.RevokeReason));
        Assert.Equal(0, (await BalanceAsync(customer)).TotalLeft);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync(
            $"/api/admin/pricing/free-trips/{grant.GrantId}/revoke", new RevokeFreeTripGrantRequest("Again"))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.PostAsJsonAsync(
            "/api/admin/pricing/free-trips/FTG-missing/revoke", new RevokeFreeTripGrantRequest("Missing"))).StatusCode);
    }

    [Fact]
    public async Task Two_checkouts_at_once_cannot_both_use_the_last_free_trip()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), At("Home"), At("Fabric market"), null, AcceptCancellationTerms: true);
        await GrantAsync(admin, new GrantFreeTripsRequest(customer.UserId, 1, "Welcome offer", null));

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => customer.Http.PostAsJsonAsync("/api/orders", request with { AcceptCancellationTerms = true })));
        var placed = new List<OrderDetailResponse>();
        foreach (var r in responses)
        {
            Assert.True(r.StatusCode is HttpStatusCode.Created or HttpStatusCode.Conflict, await r.Content.ReadAsStringAsync());
            if (r.StatusCode == HttpStatusCode.Created) placed.Add((await r.Content.ReadFromJsonAsync<OrderDetailResponse>())!);
        }
        Assert.NotEmpty(placed);
        Assert.True(placed.SelectMany(o => o.Charges!.Delivery!.Trips).Count(t => t.FreeTrip is not null) <= 1);
        Assert.Equal(0, (await BalanceAsync(customer)).TotalLeft);
    }

    private const int FreeTripMaxTrips = 20;

    internal static async Task<FreeTripGrantResponse> GrantAsync(TestUserClient admin, GrantFreeTripsRequest request)
    {
        var response = await admin.Http.PostAsJsonAsync("/api/admin/pricing/free-trips", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<FreeTripGrantResponse>())!;
    }

    private static async Task<FreeTripsBalanceResponse> BalanceAsync(TestUserClient customer) =>
        (await customer.Http.GetFromJsonAsync<FreeTripsBalanceResponse>("/api/pricing/me/free-trips"))!;

    private static async Task<DeliverySettingsResponse> SetMonthlyAsync(TestUserClient admin, int trips, string reason)
    {
        var response = await admin.Http.PutAsJsonAsync("/api/admin/pricing/delivery-settings", new UpdateDeliverySettingsRequest(null, reason, trips));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<DeliverySettingsResponse>())!;
    }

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
