using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Riders.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;
using static TailorFit.Api.Tests.Integration.Infrastructure.TestHandovers;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T21: every pickup and drop-off needs the other person's 4-digit code (a photo of the goods is optional); the verified drop-off at the
/// tailor is what puts the fabric with them (advance paid, no more cancelling); customers and tailors follow the rider
/// only as far as their privacy rules allow. Each test works on its own patch of the map.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class HandoverTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task Each_side_holds_its_own_code_and_nobody_can_skip_the_handover_by_hand()
    {
        var (customer, tailor, rider, orderId) = await FabricRunAcceptedAsync();
        var trip = await ActiveTripAsync(rider, orderId);
        Assert.Equal("Pickup", trip.NextHandover);

        var customerCode = await CodeAsync(customer, orderId, trip.TripId);
        var tailorCode = await CodeAsync(tailor, orderId, trip.TripId);
        Assert.Matches("^[0-9]{4}$", customerCode);
        Assert.Matches("^[0-9]{4}$", tailorCode);
        Assert.NotEqual(customerCode, tailorCode);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Null(Assert.Single((await TrackingAsync(admin, orderId)).Trips).HandoverCode);

        // The tailor can't mark the fabric received, and the drop-off can't come before the pickup.
        var byHand = await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("MaterialReceived", null, null));
        Assert.Equal(HttpStatusCode.Conflict, byHand.StatusCode);
        Assert.Contains("4-digit code", await byHand.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Conflict,
            (await rider.Http.PostAsJsonAsync($"/api/riders/me/trips/{trip.TripId}/handovers/dropoff/photo", new HandoverPhotoUploadRequest("image/jpeg"))).StatusCode);

        // A code is required, and an optional photo must be this handover's own upload.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(rider, trip.TripId, "pickup", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(rider, trip.TripId, "pickup", customerCode, $"handovers/{trip.TripId}/pickup/never-uploaded.jpg")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(rider, trip.TripId, "pickup", customerCode, "riders/someone-elses-photo.jpg")).StatusCode);

        // Another rider can't touch the trip.
        var (stranger, _) = await TestRiders.OnlineAtAsync(api, 80, 170);
        var photo = await PhotoAsync(api, rider, trip.TripId, "pickup");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(stranger, trip.TripId, "pickup", customerCode, photo)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.GetAsync($"/api/riders/me/trips/{trip.TripId}")).StatusCode);

        // The tailor's code doesn't open the customer's handover.
        var wrong = await SendAsync(rider, trip.TripId, "pickup", tailorCode, photo);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("4 tries left", await wrong.Content.ReadAsStringAsync());

        var picked = await HandOverAsync(api, rider, customer, orderId, "pickup");
        Assert.Equal(("Dropoff", "Assigned"), (picked.NextHandover, picked.Status));
        Assert.Null(Assert.Single(Assert.Single((await TrackingAsync(customer, orderId)).Trips).Handovers).PhotoUrl);
        Assert.NotNull(picked.PickedUpAtUtc);
        Assert.Null(await CodeAsync(customer, orderId, trip.TripId));
        Assert.Equal(tailorCode, await CodeAsync(tailor, orderId, trip.TripId));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Fabric on its way");
        Assert.Equal("MaterialPickup", (await TimelineAsync(customer, orderId)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(rider, trip.TripId, "pickup", customerCode, photo)).StatusCode);
    }

    [Fact]
    public async Task The_verified_drop_off_at_the_tailor_pays_the_advance_and_locks_cancellation()
    {
        var (customer, tailor, rider, orderId) = await FabricRunAcceptedAsync();
        await HandOverAsync(api, rider, customer, orderId, "pickup", withPhoto: true);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Empty((await MoneyAsync(admin, orderId)).Payouts!);

        var done = await HandOverAsync(api, rider, tailor, orderId, "dropoff", withPhoto: true);
        Assert.Equal("Completed", done.Status);

        var timeline = await TimelineAsync(customer, orderId);
        Assert.Equal(("MaterialReceived", "System"), (timeline.Status, timeline.Events[^1].Actor));
        Assert.Contains("handover", timeline.Events[^1].Reason);
        var payouts = (await MoneyAsync(admin, orderId)).Payouts!;
        Assert.Contains(payouts, p => p.Purpose == "TailorAdvance");
        Assert.Contains(payouts, p => p.Purpose == "TripPay" && p.UserId == rider.UserId);
        Assert.DoesNotContain("Cancelled", (await TimelineAsync(admin, orderId)).NextActions);

        // Both handovers are on record, with the optional photos for operations and the customer.
        var tracking = Assert.Single((await TrackingAsync(customer, orderId)).Trips);
        Assert.Equal(("Completed", 2), (tracking.Stage, tracking.Handovers.Count));
        Assert.All(tracking.Handovers, h => Assert.StartsWith("https://storage.integration.test/get/handovers/", h.PhotoUrl));
        var trip = (await admin.Http.GetFromJsonAsync<AdminTripResponse>($"/api/admin/dispatch/trips/{tracking.TripId}"))!;
        Assert.Equal(["Pickup", "Dropoff"], trip.Handovers!.Select(h => h.Stage));
        Assert.All(trip.Handovers!, h => Assert.NotNull(h.PhotoUrl));

        // T41 retention: a year on, the photos of an order that is still running are kept as evidence.
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<HandoverPhotoRetentionSweep>().RunAsync(DateTimeOffset.UtcNow.AddDays(365));
        Assert.All((await TrackingAsync(customer, orderId)).Trips.Single().Handovers, h => Assert.NotNull(h.PhotoUrl));
    }

    [Fact]
    public async Task Five_wrong_codes_replace_the_code_and_pause_the_handover()
    {
        var (customer, _, rider, orderId) = await FabricRunAcceptedAsync();
        var trip = await ActiveTripAsync(rider, orderId);
        var code = (await CodeAsync(customer, orderId, trip.TripId))!;
        var wrongCode = ((int.Parse(code) + 1) % 10_000).ToString("D4");
        var photo = await PhotoAsync(api, rider, trip.TripId, "pickup");

        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(rider, trip.TripId, "pickup", wrongCode, photo)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(rider, trip.TripId, "pickup", wrongCode, photo)).StatusCode);

        var newCode = await CodeAsync(customer, orderId, trip.TripId);
        Assert.NotEqual(code, newCode);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "New handover code" && !n.Body.Contains(newCode!));
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Handover code locked" && n.Body.Contains(trip.TripId));

        // Even the right code waits until the pause ends.
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(rider, trip.TripId, "pickup", newCode, photo)).StatusCode);
        Assert.NotNull((await ActiveTripAsync(rider, orderId)).HandoverLockedUntilUtc);
    }

    [Fact]
    public async Task A_customer_can_turn_their_pin_off_but_the_tailor_handover_still_needs_one()
    {
        var (customer, tailor, rider, orderId) = await FabricRunAcceptedAsync();
        Assert.True((await customer.Http.GetFromJsonAsync<HandoverPinSettingResponse>("/api/customers/me/handover-pin"))!.RequirePin);
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.PutAsJsonAsync("/api/customers/me/handover-pin", new { })).StatusCode);

        var off = await customer.Http.PutAsJsonAsync("/api/customers/me/handover-pin", new HandoverPinSettingRequest(false));
        Assert.Equal(HttpStatusCode.OK, off.StatusCode);
        Assert.False((await off.Content.ReadFromJsonAsync<HandoverPinSettingResponse>())!.RequirePin);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Delivery PIN turned off");
        Assert.False((await TrackingAsync(customer, orderId)).CustomerPinRequired);

        // The customer's own handover: nothing to enter.
        var trip = await ActiveTripAsync(rider, orderId);
        var mine = (await rider.Http.GetFromJsonAsync<RiderTripResponse>($"/api/riders/me/trips/{trip.TripId}"))!;
        Assert.Equal(("Pickup", (bool?)false), (mine.NextHandover, mine.NextHandoverNeedsPin));
        var picked = await SendAsync(rider, trip.TripId, "pickup", null);
        Assert.Equal(HttpStatusCode.OK, picked.StatusCode);
        var after = (await picked.Content.ReadFromJsonAsync<RiderTripResponse>())!;
        Assert.Equal(("Dropoff", (bool?)true), (after.NextHandover, after.NextHandoverNeedsPin));

        // The tailor's handover releases money, so it always needs the tailor's PIN.
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(rider, trip.TripId, "dropoff", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(rider, trip.TripId, "dropoff", await CodeAsync(tailor, orderId, trip.TripId))).StatusCode);
        Assert.Equal("MaterialReceived", (await TimelineAsync(customer, orderId)).Status);

        var on = await customer.Http.PutAsJsonAsync("/api/customers/me/handover-pin", new HandoverPinSettingRequest(true));
        Assert.True((await on.Content.ReadFromJsonAsync<HandoverPinSettingResponse>())!.RequirePin);
    }

    [Fact]
    public async Task An_admin_can_record_a_handover_with_a_reason_when_the_app_cant()
    {
        var (customer, _, rider, orderId) = await FabricRunAcceptedAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        var noReason = await admin.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("MaterialReceived", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        var moved = await admin.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions",
            new OrderTransitionRequest("MaterialReceived", "Rider's phone died; tailor confirmed by phone call", null));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        Assert.Equal("MaterialReceived", (await TimelineAsync(customer, orderId)).Status);
        var trips = await rider.Http.GetFromJsonAsync<TailorFit.BuildingBlocks.Application.PagedResponse<RiderTripResponse>>("/api/riders/me/trips?group=completed");
        Assert.Single(trips!.Items, t => t.OrderId == orderId);
    }

    [Fact]
    public async Task The_customer_follows_the_rider_live_and_the_tailor_never_sees_where_the_customer_is()
    {
        var place = NewPlace();
        var (rider, riderId) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, tailor, orderId) = await PaidFabricOrderAsync(place);
        await AcceptAsync(rider);
        var outsider = await api.CreateClientAsync(TestRoles.Customer);
        Assert.Equal(HttpStatusCode.NotFound, (await outsider.Http.GetAsync($"/api/orders/{orderId}/tracking")).StatusCode);

        // Heading to the customer: the customer sees the rider and an ETA from a road route; the tailor sees neither.
        var mine = Assert.Single((await TrackingAsync(customer, orderId)).Trips);
        Assert.Equal(("HeadingToPickup", "Motorcycle"), (mine.Stage, mine.RiderVehicleType));
        Assert.Equal(place.Lat + 0.001, mine.RiderLocation!.Latitude, 6);
        Assert.False(mine.RiderLocation.IsStale);
        Assert.Equal(("Pickup", "Route", FakeGoogleRoutes.DefaultMeters), (mine.Eta!.Toward, mine.Eta.Source, mine.Eta.DistanceMeters));
        var tailorView = Assert.Single((await TrackingAsync(tailor, orderId)).Trips);
        Assert.Null(tailorView.RiderLocation);
        Assert.Null(tailorView.Eta);

        await BroadcastAsync(rider, riderId, place.Lat + 0.002, place.Lng);
        var live = api.LiveUpdates.SentTo<TripLocationEvent>(customer.UserId, RiderLocationBroadcaster.EventName).Last(e => e.OrderId == orderId);
        Assert.Equal((place.Lat + 0.002, "HeadingToPickup"), (live.Latitude!.Value, live.Stage));
        Assert.Empty(api.LiveUpdates.SentTo<TripLocationEvent>(tailor.UserId, RiderLocationBroadcaster.EventName).Where(e => e.OrderId == orderId));

        // With the fabric on its way to the tailor, the tailor learns when it arrives, but not where the rider is.
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await BroadcastAsync(rider, riderId, place.Lat + 0.01, place.Lng);
        var toTailor = api.LiveUpdates.SentTo<TripLocationEvent>(tailor.UserId, RiderLocationBroadcaster.EventName).Single(e => e.OrderId == orderId);
        Assert.Equal(("HeadingToDropoff", "Dropoff"), (toTailor.Stage, toTailor.Eta!.Toward));
        Assert.Null(toTailor.Latitude);
        Assert.Null(toTailor.Longitude);
        tailorView = Assert.Single((await TrackingAsync(tailor, orderId)).Trips);
        Assert.Null(tailorView.RiderLocation);
        Assert.Equal("Dropoff", tailorView.Eta!.Toward);
    }

    private static int _places;

    /// <summary>A fresh spot for each call, 0.1 degrees (about 11 km) from the last, so tests never share riders.</summary>
    private static (double Lat, double Lng) NewPlace()
    {
        var n = Interlocked.Increment(ref _places) * 2;
        return (-50 + n * 0.1, -170 + n * 0.1);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, TestUserClient Rider, string OrderId)> FabricRunAcceptedAsync()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, tailor, orderId) = await PaidFabricOrderAsync(place);
        await AcceptAsync(rider);
        return (customer, tailor, rider, orderId);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> PaidFabricOrderAsync((double Lat, double Lng) place)
    {
        var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var at = new OrderAddressDto("Home", "Handoverville", "Lagos", "NG", null, "+2348012345678", null, place.Lat, place.Lng);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, await MeasurementVersionAsync(customer), at, at with { Line = "Fabric market" }, null, AcceptCancellationTerms: true));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var orderId = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;
        var accepted = await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Accepted", null, null));
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);

        // Paid through the real payment path, so the escrow holds money for the advance.
        var checkout = await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null);
        Assert.True(checkout.StatusCode == HttpStatusCode.Created, await checkout.Content.ReadAsStringAsync());
        var reference = (await checkout.Content.ReadFromJsonAsync<PaymentCheckoutResponse>())!.Reference;
        api.Paystack.Complete(reference);
        var body = FakePaystack.ChargeSuccess(reference);
        var webhook = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        webhook.Content.Headers.ContentType = new("application/json");
        webhook.Headers.Add("x-paystack-signature", FakePaystack.Sign(body));
        Assert.Equal(HttpStatusCode.OK, (await api.CreateAnonymousClient().SendAsync(webhook)).StatusCode);
        Assert.Equal("MaterialPickup", (await TimelineAsync(customer, orderId)).Status);
        return (customer, tailor, orderId);
    }

    private static async Task AcceptAsync(TestUserClient rider)
    {
        var offers = await rider.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers");
        var accepted = await rider.Http.PostAsync($"/api/riders/me/offers/{Assert.Single(offers!).OfferId}/accept", null);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    /// <summary>What a location ping does after storing the position (pings themselves are limited to one per 10 seconds).</summary>
    private async Task BroadcastAsync(TestUserClient rider, string riderId, double lat, double lng)
    {
        await api.RiderLocations.UpdateAsync(riderId, lat, lng);
        using var scope = api.Services.CreateScope();
        foreach (var listener in scope.ServiceProvider.GetServices<IRiderLocationListener>())
            await listener.OnLocationAsync(rider.UserId, new RiderPosition(riderId, lat, lng, DateTimeOffset.UtcNow));
    }

    private static async Task<OrderTrackingResponse> TrackingAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTrackingResponse>($"/api/orders/{orderId}/tracking"))!;

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;

    private static async Task<OrderMoneyResponse> MoneyAsync(TestUserClient admin, string orderId) =>
        (await admin.Http.GetFromJsonAsync<OrderMoneyResponse>($"/api/admin/payments/orders/{orderId}"))!;
}
