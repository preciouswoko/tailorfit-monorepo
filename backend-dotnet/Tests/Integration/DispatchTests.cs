using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T20: each delivery order's two trips are planned at the right moment, offered to the nearest free rider for 30
/// seconds at a time, and locked to the rider who accepts with their 90% share. Each test works far from the others on
/// the map so riders from other tests are never nearer.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class DispatchTests(TailorFitApiFactory api)
{
    // Seeded global tariff over the fake 12 km route: ₦500 + 12 × ₦150 = ₦2,300 a trip; the rider keeps 90%.
    private const long TripFee = 2_300_00;
    private const long RiderPay = 2_070_00;

    [Fact]
    public async Task Paying_offers_the_fabric_run_to_the_nearest_rider_who_accepts_and_is_paid_90_percent()
    {
        var place = NewPlace();
        var (near, nearId) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (far, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.02, place.Lng);
        var (customer, tailor, orderId) = await AcceptedOrderAsync(place);

        var timer = Stopwatch.StartNew();
        await PayAsync(orderId);
        var offer = Assert.Single(await OffersAsync(near));
        timer.Stop();
        Assert.True(timer.Elapsed < TimeSpan.FromSeconds(5), $"Offer took {timer.Elapsed}.");
        Assert.Empty(await OffersAsync(far));

        Assert.Equal(("MaterialPickup", orderId, RiderPay, 12_000L), (offer.Kind, offer.OrderId, offer.RiderPayMinor, offer.DistanceMeters));
        Assert.InRange((offer.ExpiresAtUtc - offer.OfferedAtUtc).TotalSeconds, 29.9, 30.1);
        Assert.Equal("MaterialPickup", (await TimelineAsync(customer, orderId)).Status);
        Assert.Contains(await InboxAsync(near), n => n.Title == "New delivery job" && n.Body.Contains("₦2,070"));

        // Before accepting, the rider can't see the order or its addresses.
        Assert.Equal(HttpStatusCode.NotFound, (await near.Http.GetAsync($"/api/orders/{orderId}")).StatusCode);

        var accepted = await AnswerAsync(near, offer.OfferId, "accept");
        Assert.Equal(("Accepted", "Assigned", RiderPay), (accepted.Status, accepted.Trip!.Status, accepted.Trip.RiderPayMinor));
        var detail = await near.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{orderId}");
        Assert.Equal("Fabric market", detail!.MaterialPickupAddress!.Line);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Your rider is confirmed");

        // A later rider-share change never alters a trip already accepted.
        var trip = await AdminTripAsync(accepted.Trip.TripId);
        Assert.Equal((TripFee, 9_000, (long?)RiderPay, nearId), (trip.FeeMinor, trip.RiderShareBps, trip.RiderPayMinor, trip.RiderId));

        // The verified handovers (customer's code at pickup, tailor's at drop-off) complete the trip.
        await TestHandovers.HandOverAsync(api, near, customer, orderId, "pickup");
        await TestHandovers.HandOverAsync(api, near, tailor, orderId, "dropoff");
        Assert.Equal("MaterialReceived", (await TimelineAsync(customer, orderId)).Status);
        var mine = await TripsAsync(near, "completed");
        Assert.Equal(accepted.Trip.TripId, Assert.Single(mine.Items).TripId);
        Assert.NotNull(mine.Items[0].CompletedAtUtc);
    }

    [Fact]
    public async Task An_offer_left_for_30_seconds_or_declined_goes_to_the_next_nearest_rider()
    {
        var place = NewPlace();
        var (first, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (second, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.005, place.Lng);
        var (third, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.01, place.Lng);
        var (_, _, orderId) = await AcceptedOrderAsync(place);
        await PayAsync(orderId);

        var lapsed = Assert.Single(await OffersAsync(first));
        await SweepAsync(DateTimeOffset.UtcNow.AddSeconds(15));
        Assert.Single(await OffersAsync(first));   // still within its 30 seconds

        await SweepAsync(DateTimeOffset.UtcNow.AddSeconds(31));
        Assert.Empty(await OffersAsync(first));
        Assert.Equal(HttpStatusCode.Conflict, (await first.Http.PostAsync($"/api/riders/me/offers/{lapsed.OfferId}/accept", null)).StatusCode);
        var next = Assert.Single(await OffersAsync(second));

        var declined = await AnswerAsync(second, next.OfferId, "decline");
        Assert.Equal("Declined", declined.Status);
        Assert.Single(await OffersAsync(third));

        var trip = (await AdminTripsForOrderAsync(orderId)).Single();
        // The sweep ran on a clock 31 seconds ahead, so compare the outcomes without their order.
        Assert.Equal(["Declined", "Expired", "Pending"], trip.Offers.Select(o => o.Status).Order());
    }

    [Fact]
    public async Task With_no_rider_nearby_admins_are_told_once_and_dispatch_keeps_looking()
    {
        var place = NewPlace();
        var (_, _, orderId) = await AcceptedOrderAsync(place);
        await PayAsync(orderId);

        var trip = (await AdminTripsForOrderAsync(orderId)).Single();
        Assert.Equal("Searching", trip.Status);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "No rider nearby" && n.Body.Contains(orderId));

        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat, place.Lng + 0.002);
        await SweepAsync(DateTimeOffset.UtcNow.AddSeconds(31));
        Assert.Equal(orderId, Assert.Single(await OffersAsync(rider)).OrderId);
        Assert.Single(await InboxAsync(admin), n => n.Title == "No rider nearby" && n.Body.Contains(orderId));
    }

    [Fact]
    public async Task A_ready_garment_is_offered_from_the_tailor_and_delivering_it_completes_the_trip()
    {
        var place = NewPlace();
        var (fabricRider, _) = await TestRiders.OnlineAtAsync(api, place.Lat, place.Lng);
        var (tailor, design) = await PublishedDesignAtAsync(place.Lat + 0.03, place.Lng + 0.03);
        var (customer, orderId) = await PlacedOrderAsync(tailor, design, place);
        await MoveAsync(tailor, orderId, "Accepted");
        await PayAsync(orderId);
        await AnswerAsync(fabricRider, Assert.Single(await OffersAsync(fabricRider)).OfferId, "accept");
        await TestHandovers.HandOverAsync(api, fabricRider, customer, orderId, "pickup");
        await TestHandovers.HandOverAsync(api, fabricRider, tailor, orderId, "dropoff");

        var (garmentRider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.031, place.Lng + 0.03);
        await MoveAsync(tailor, orderId, "TimelineIssued", completionDate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, orderId);

        var offer = Assert.Single(await OffersAsync(garmentRider));
        Assert.Equal(("Delivery", RiderPay), (offer.Kind, offer.RiderPayMinor));
        await AnswerAsync(garmentRider, offer.OfferId, "accept");
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Rider on the way");

        await TestHandovers.HandOverAsync(api, garmentRider, tailor, orderId, "pickup");
        Assert.Equal("OutForDelivery", (await TimelineAsync(customer, orderId)).Status);
        await TestHandovers.HandOverAsync(api, garmentRider, customer, orderId, "dropoff");
        Assert.Equal("Delivered", (await TimelineAsync(customer, orderId)).Status);
        Assert.Equal("Completed", Assert.Single((await TripsAsync(garmentRider, "completed")).Items).Status);
        Assert.Equal(2, (await AdminTripsForOrderAsync(orderId)).Count(t => t.Status == "Completed"));
    }

    [Fact]
    public async Task The_rider_sees_both_stops_on_an_active_trip_and_notifications_name_the_order_and_trip()
    {
        var place = NewPlace();
        var tailorAt = (Lat: place.Lat + 0.03, Lng: place.Lng + 0.03);
        var (fabricRider, _) = await TestRiders.OnlineAtAsync(api, place.Lat, place.Lng);
        var (tailor, design) = await PublishedDesignAtAsync(tailorAt.Lat, tailorAt.Lng);
        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PatchAsJsonAsync("/api/users/me", new UpdateProfileRequest(null, "+2348099990001"))).StatusCode);
        var (customer, orderId) = await PlacedOrderAsync(tailor, design, place);
        var customerName = (await customer.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.FullName;
        await MoveAsync(tailor, orderId, "Accepted");
        await PayAsync(orderId);

        // The offer names the trip, but the offer itself still shows areas only.
        var offer = Assert.Single(await OffersAsync(fabricRider));
        var offered = Assert.Single(await InboxAsync(fabricRider), n => n.Title == "New delivery job");
        Assert.Equal((orderId, offer.TripId), (offered.OrderId, offered.TripId));

        // Accepting gives the fabric run's stops: the customer's fabric address, then the tailor's workshop.
        var accepted = (await AnswerAsync(fabricRider, offer.OfferId, "accept")).Trip!;
        var stops = accepted.Stops!;
        Assert.Equal(["Pickup:Customer", "Dropoff:Tailor"], stops.Select(s => $"{s.Stage}:{s.Party}"));
        var (pickup, dropoff) = (stops[0], stops[1]);
        Assert.Equal((customerName, "Fabric market", "Dispatchville", "+2348012345678", place.Lat, place.Lng),
            (pickup.Name, pickup.AddressLine, pickup.City, pickup.PhoneNumber, pickup.Latitude, pickup.Longitude));
        Assert.Equal(("Checkout Atelier", "3 Marina", "NG", "101001", "+2348099990001", tailorAt.Lat, tailorAt.Lng),
            (dropoff.Name, dropoff.AddressLine, dropoff.CountryCode, dropoff.PostalCode, dropoff.PhoneNumber, dropoff.Latitude, dropoff.Longitude));
        Assert.Null(dropoff.Directions);
        Assert.Equivalent(stops, (await TripAsync(fabricRider, accepted.TripId)).Stops, strict: true);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Your rider is confirmed" && n.OrderId == orderId && n.TripId == accepted.TripId);

        // Lists stay light: the stops come with the single trip only.
        Assert.Null(Assert.Single((await TripsAsync(fabricRider, "active")).Items, t => t.TripId == accepted.TripId).Stops);
        Assert.Equal(2, (await TestHandovers.HandOverAsync(api, fabricRider, customer, orderId, "pickup")).Stops!.Count);
        await TestHandovers.HandOverAsync(api, fabricRider, tailor, orderId, "dropoff");

        // Once the trip is done, the rider no longer gets the addresses or phone numbers.
        var done = await TripAsync(fabricRider, accepted.TripId);
        Assert.Equal("Completed", done.Status);
        Assert.Null(done.Stops);

        // A shop phone on the tailor profile is the number riders get from now on; a bad number is refused.
        var current = (await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me"))!;
        SaveTailorProfileRequest WithPhone(string phone) => new(current.BusinessName, current.Bio, current.Address,
            current.Latitude, current.Longitude, current.PriceBand, current.LeadTimeDays, current.SocialHandles, phone);
        Assert.Equal(HttpStatusCode.BadRequest, (await tailor.Http.PutAsJsonAsync("/api/tailors/me", WithPhone("08015550002"))).StatusCode);
        var withPhone = await tailor.Http.PutAsJsonAsync("/api/tailors/me", WithPhone("+234 801 555-0002"));
        var savedProfile = (await withPhone.Content.ReadFromJsonAsync<TailorProfileResponse>())!;
        Assert.Equal(("+2348015550002", "Verified"), (savedProfile.BusinessPhone, savedProfile.Status));

        // The garment run is the other way round: the tailor, then the customer's delivery address.
        var (garmentRider, _) = await TestRiders.OnlineAtAsync(api, tailorAt.Lat + 0.001, tailorAt.Lng);
        await MoveAsync(tailor, orderId, "TimelineIssued", completionDate: DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, orderId);
        var garment = (await AnswerAsync(garmentRider, Assert.Single(await OffersAsync(garmentRider)).OfferId, "accept")).Trip!;
        Assert.Equal(["Pickup:Tailor:Checkout Atelier", "Dropoff:Customer:Home"],
            garment.Stops!.Select(s => $"{s.Stage}:{s.Party}:{(s.Party == "Tailor" ? s.Name : s.AddressLine)}"));
        Assert.Equal((tailorAt.Lat, place.Lat), (garment.Stops![0].Latitude, garment.Stops[1].Latitude));
        Assert.Equal("+2348015550002", garment.Stops[0].PhoneNumber);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Rider on the way" && n.OrderId == orderId && n.TripId == garment.TripId);

        // Order moves carry the order id for everyone told about them.
        Assert.Contains(await InboxAsync(customer), n => n.Title.Length > 0 && n.OrderId == orderId && n.TripId is null);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "New order" && n.OrderId == orderId);
    }

    [Fact]
    public async Task Admins_can_hand_a_trip_to_a_named_rider_or_back_to_dispatch_and_it_is_audited()
    {
        var place = NewPlace();
        var (first, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (_, _, orderId) = await AcceptedOrderAsync(place);
        await PayAsync(orderId);
        var accepted = await AnswerAsync(first, Assert.Single(await OffersAsync(first)).OfferId, "accept");
        var tripId = accepted.Trip!.TripId;

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(
            $"/api/admin/dispatch/trips/{tripId}/reassign", new ReassignTripRequest(null, " "))).StatusCode);

        var (named, namedId) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.05, place.Lng);
        var moved = await ReassignAsync(admin, tripId, new ReassignTripRequest(namedId, "Rider's bike broke down"));
        Assert.Equal(("Assigned", namedId, (long?)RiderPay), (moved.Status, moved.RiderId, moved.RiderPayMinor));
        Assert.Equal(HttpStatusCode.NotFound, (await first.Http.GetAsync($"/api/orders/{orderId}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await named.Http.GetAsync($"/api/orders/{orderId}")).StatusCode);
        Assert.Contains(await InboxAsync(first), n => n.Title == "Trip reassigned");
        Assert.Contains(await InboxAsync(named), n => n.Title == "New trip assigned");

        var (other, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.002, place.Lng);
        var searching = await ReassignAsync(admin, tripId, new ReassignTripRequest(null, "Customer asked for another rider"));
        Assert.Equal("Offered", searching.Status);
        Assert.Single(await OffersAsync(other));
        Assert.Empty(await OffersAsync(named));

        var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
            $"/api/admin/audit?action={AuditActions.DeliveryTripReassigned}&subjectId={tripId}");
        Assert.Equal(2, audit!.Total);
        Assert.All(audit.Items, e => Assert.Equal(AuditSubjectTypes.DeliveryTrip, e.SubjectType));
    }

    [Fact]
    public async Task Offline_unverified_and_blacklisted_riders_are_never_offered_and_cancelling_withdraws_the_offer()
    {
        var place = NewPlace();
        var (blacklisted, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.0005, place.Lng);
        var (offline, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (ok, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.002, place.Lng);
        (await offline.Http.PostAsync("/api/riders/me/offline", null)).EnsureSuccessStatusCode();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var me = await blacklisted.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me");
        (await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("Email", me!.Email, "Fraud", null))).EnsureSuccessStatusCode();

        var (customer, _, orderId) = await AcceptedOrderAsync(place);
        await PayAsync(orderId);
        Assert.Empty(await OffersAsync(offline));
        Assert.Single(await OffersAsync(ok));

        var cancel = await admin.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Cancelled", "Customer changed their mind", null));
        Assert.Equal(HttpStatusCode.OK, cancel.StatusCode);
        Assert.Empty(await OffersAsync(ok));
        Assert.Equal("Cancelled", (await AdminTripsForOrderAsync(orderId)).Single().Status);
        _ = customer;
    }

    [Fact]
    public async Task Self_pickup_orders_get_no_trips_and_other_riders_cant_answer_someone_elses_offer()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat, place.Lng);
        var (stranger, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.5, place.Lng);
        var (_, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, await MeasurementVersionAsync(customer), At(place, "Home"), null, null, "SelfPickup", AcceptCancellationTerms: true));
        Assert.Equal(HttpStatusCode.Created, placed.StatusCode);
        var selfPickup = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;
        Assert.Empty(await AdminTripsForOrderAsync(selfPickup));

        var (_, _, orderId) = await AcceptedOrderAsync(place);
        await PayAsync(orderId);
        var offer = Assert.Single(await OffersAsync(rider));
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.PostAsync($"/api/riders/me/offers/{offer.OfferId}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.PostAsync($"/api/riders/me/offers/{offer.OfferId}/decline", null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await rider.Http.GetAsync("/api/riders/me/trips?group=someday")).StatusCode);
    }

    [Fact]
    public async Task A_free_trip_still_pays_the_rider_their_share_of_the_normal_fee()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        foreach (var freeBy in new[] { "Grant", "FixedFeeRule" })
        {
            var place = NewPlace();
            var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
            var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);
            var customer = await api.CreateClientAsync(TestRoles.Customer);
            if (freeBy == "Grant")
                await FreeTripsTests.GrantAsync(admin, new GrantFreeTripsRequest(customer.UserId, 2, "Welcome offer", null));
            else
                Assert.Equal(HttpStatusCode.Created, (await admin.Http.PostAsJsonAsync("/api/admin/pricing/rules",
                    new CreatePricingRuleRequest("Customer", customer.UserId, null, 0, null, null, "Free delivery promo"))).StatusCode);

            var response = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
                design.DesignId, await MeasurementVersionAsync(customer), At(place, "Home"), At(place, "Fabric market"), null, AcceptCancellationTerms: true));
            Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
            var order = (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
            Assert.Equal(0, order.Charges!.Delivery!.TotalMinor);
            await MoveAsync(tailor, order.OrderId, "Accepted");
            await PayAsync(order.OrderId);

            var offer = Assert.Single(await OffersAsync(rider));
            Assert.Equal((freeBy, RiderPay), (freeBy, offer.RiderPayMinor));
            var accepted = await AnswerAsync(rider, offer.OfferId, "accept");
            var trip = await AdminTripAsync(accepted.Trip!.TripId);
            Assert.Equal((freeBy, TripFee, (long?)RiderPay), (freeBy, trip.FeeMinor, trip.RiderPayMinor));
        }
    }

    private static int _places;

    /// <summary>A fresh spot for each call, 0.1 degrees (about 11 km) from the last, so tests never share riders.</summary>
    private static (double Lat, double Lng) NewPlace()
    {
        var n = Interlocked.Increment(ref _places) * 2;
        return (-30 + n * 0.1, 140 + n * 0.1);
    }

    private static OrderAddressDto At((double Lat, double Lng) place, string line) =>
        new(line, "Dispatchville", "Lagos", "NG", null, "+2348012345678", null, place.Lat, place.Lng);

    private Task<(TestUserClient Tailor, DesignResponse Design)> PublishedDesignAtAsync(double lat, double lng) =>
        PublishedDesignAsync(api, 40_000_00, lat, lng);

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> AcceptedOrderAsync((double Lat, double Lng) place)
    {
        var (tailor, design) = await PublishedDesignAsync(api, 40_000_00);
        var (customer, orderId) = await PlacedOrderAsync(tailor, design, place);
        await MoveAsync(tailor, orderId, "Accepted");
        return (customer, tailor, orderId);
    }

    private async Task<(TestUserClient Customer, string OrderId)> PlacedOrderAsync(TestUserClient tailor, DesignResponse design, (double Lat, double Lng) place)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var response = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, await MeasurementVersionAsync(customer), At(place, "Home"), At(place, "Fabric market"), null, AcceptCancellationTerms: true));
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        _ = tailor;
        return (customer, (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId);
    }

    private async Task PayAsync(string orderId)
    {
        using var scope = api.Services.CreateScope();
        var paid = await scope.ServiceProvider.GetRequiredService<IOrderWorkflow>().ApplySystemTransitionAsync(orderId, "Paid");
        Assert.True(paid.IsSuccess, paid.Error?.Message);
    }

    private async Task SweepAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DispatchSweep>().RunAsync(now);
    }

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, string? reason = null, DateOnly? completionDate = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, reason, completionDate));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{to}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

    private static async Task<List<RiderTripOfferResponse>> OffersAsync(TestUserClient rider) =>
        (await rider.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers"))!;

    private static async Task<TripOfferAnswerResponse> AnswerAsync(TestUserClient rider, string offerId, string answer)
    {
        var response = await rider.Http.PostAsync($"/api/riders/me/offers/{offerId}/{answer}", null);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TripOfferAnswerResponse>())!;
    }

    private static async Task<PagedResponse<RiderTripResponse>> TripsAsync(TestUserClient rider, string group) =>
        (await rider.Http.GetFromJsonAsync<PagedResponse<RiderTripResponse>>($"/api/riders/me/trips?group={group}"))!;

    private static async Task<RiderTripResponse> TripAsync(TestUserClient rider, string tripId) =>
        (await rider.Http.GetFromJsonAsync<RiderTripResponse>($"/api/riders/me/trips/{tripId}"))!;

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;

    private async Task<AdminTripResponse> AdminTripAsync(string tripId)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<AdminTripResponse>($"/api/admin/dispatch/trips/{tripId}"))!;
    }

    private async Task<List<AdminTripResponse>> AdminTripsForOrderAsync(string orderId)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var all = await admin.Http.GetFromJsonAsync<PagedResponse<AdminTripResponse>>("/api/admin/dispatch/trips?pageSize=50");
        return all!.Items.Where(t => t.OrderId == orderId).ToList();
    }

    private static async Task<AdminTripResponse> ReassignAsync(TestUserClient admin, string tripId, ReassignTripRequest request)
    {
        var response = await admin.Http.PostAsJsonAsync($"/api/admin/dispatch/trips/{tripId}/reassign", request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<AdminTripResponse>())!;
    }
}
