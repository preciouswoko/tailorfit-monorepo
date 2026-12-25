using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Pricing.Domain;
using TailorFit.Modules.Support.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;
using static TailorFit.Api.Tests.Integration.Infrastructure.TestHandovers;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T29, when things go wrong (PRD section 8):
/// <list type="bullet">
/// <item>the customer isn't there for the rider</item>
/// <item>the tailor misses the date, with one extension the customer must accept</item>
/// <item>fit remakes</item>
/// <item>lost or damaged item claims</item>
/// </list>
/// Costs follow responsibility: a late tailor or a remake is charged to the tailor and recovered from their payouts. Each
/// test works on its own patch of the map.
/// </summary>
[Collection(IntegrationCollection.Name)]
public partial class ExceptionFlowTests(TailorFitApiFactory api)
{
    private const long Price = 50_000_00;
    private static readonly long GarmentTax = CheckoutCalculator.IncludedTax(Price, Unit.OrderTransitionTests.VatBps);
    private static readonly long TailorShare = (long)Math.Round((Price - GarmentTax) * 0.8m, MidpointRounding.AwayFromZero);
    private static int _places;

    private static (double Lat, double Lng) NewPlace()
    {
        var n = Interlocked.Increment(ref _places);
        return (-20 - n * 0.4, 150 - n * 0.4);
    }

    [Fact]
    public async Task Three_missed_fabric_pickups_cancel_the_order_and_refund_all_but_the_riders_trips()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, _, orderId) = await PaidOrderAsync(place, withFabric: true);

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            await AcceptAsync(rider);
            var trip = await ActiveTripAsync(rider, orderId);
            if (attempt == 1)
            {
                // The rider must really be at the address, and can only report it at the customer's stop.
                var far = await ReportAsync(rider, trip.TripId, place.Lat + 0.05, place.Lng);
                Assert.Equal(HttpStatusCode.BadRequest, far.StatusCode);
                Assert.Contains("from the address", await far.Content.ReadAsStringAsync());
                Assert.Equal(HttpStatusCode.BadRequest, (await rider.Http.PostAsJsonAsync(
                    $"/api/riders/me/trips/{trip.TripId}/customer-unavailable", new CustomerUnavailableRequest(null, null, null))).StatusCode);
            }

            var reported = await ReportAsync(rider, trip.TripId, place.Lat, place.Lng);
            Assert.True(reported.StatusCode == HttpStatusCode.OK, await reported.Content.ReadAsStringAsync());
            Assert.Equal("Completed", (await reported.Content.ReadFromJsonAsync<RiderTripResponse>())!.Status);
            if (attempt == 3) break;

            // The next trip waits for the customer: no rider is asked until they choose a time.
            var waiting = (await TrackingAsync(customer, orderId)).Trips.Single(t => t.Status == "Searching");
            Assert.Equal(("AwaitingCustomer", true), (waiting.Stage, waiting.AwaitingCustomer));
            Assert.Empty((await rider.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers"))!);
            Assert.Contains(await InboxAsync(customer), n => n.Title == "We missed you");

            var stranger = await api.CreateClientAsync(TestRoles.Customer);
            Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.PostAsJsonAsync($"/api/orders/{orderId}/trips/reschedule", new RescheduleTripRequest(null))).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.PostAsJsonAsync(
                $"/api/orders/{orderId}/trips/reschedule", new RescheduleTripRequest(DateTimeOffset.UtcNow.AddDays(20)))).StatusCode);
            var rescheduled = await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/trips/reschedule", new RescheduleTripRequest(null));
            Assert.True(rescheduled.StatusCode == HttpStatusCode.OK, await rescheduled.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.Conflict,
                (await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/trips/reschedule", new RescheduleTripRequest(null))).StatusCode);
        }

        var timeline = await TimelineAsync(customer, orderId);
        Assert.Equal(("Cancelled", "System"), (timeline.Status, timeline.Events[^1].Actor));
        Assert.Contains("3 times", timeline.Events[^1].Reason);

        // The rider is paid for each verified attempt from the customer's delivery fee; the customer gets back the rest.
        var money = await MoneyAsync(orderId);
        var tripPay = money.Payouts!.Where(p => p.Purpose == "TripPay").ToList();
        Assert.Equal(3, tripPay.Count);
        var refunded = money.Refunds!.Sum(r => r.AmountMinor);
        Assert.True(refunded > 0 && refunded < money.TotalMinor);
        Assert.Equal(0, money.EscrowBalanceMinor - money.Refunds!.Where(r => r.Status == "Queued").Sum(r => r.AmountMinor - r.TaxMinor));
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId);
    }

    [Fact]
    public async Task A_missed_delivery_goes_back_to_the_workshop_and_a_remake_is_charged_to_the_tailor()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.03, place.Lng + 0.03);
        var (customer, tailor, orderId) = await PaidOrderAsync(place, withFabric: true);
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        await MoveAsync(tailor, orderId, "TimelineIssued", Today.AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, orderId);

        // First delivery: nobody home, so the garment goes back to the tailor, who reads out the drop-off code.
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, tailor, orderId, "pickup");
        var trip = await ActiveTripAsync(rider, orderId);
        var missed = await ReportAsync(rider, trip.TripId, place.Lat, place.Lng);
        Assert.True(missed.StatusCode == HttpStatusCode.OK, await missed.Content.ReadAsStringAsync());
        Assert.Equal(("Dropoff", "Assigned"), (await missed.Content.ReadFromJsonAsync<RiderTripResponse>() is var t ? (t!.NextHandover, t.Status) : default));
        Assert.True((await TrackingAsync(customer, orderId)).Trips.Single(x => x.Kind == "Delivery").ReturningToTailor);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Coming back to you");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        Assert.Equal("ReadyForPickup", (await TimelineAsync(customer, orderId)).Status);
        Assert.Equal("AwaitingCustomer", (await TrackingAsync(customer, orderId)).Trips.Single(x => x.Status == "Searching").Stage);

        // The customer picks a time, and the garment arrives.
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/trips/reschedule", new RescheduleTripRequest(null))).StatusCode);
        await DeliverWithRiderAsync(rider, customer, tailor, orderId);
        var delivered = await TimelineAsync(customer, orderId);
        Assert.Equal(("Delivered", 0, 2), (delivered.Status, delivered.Exceptions!.RemakesUsed, delivered.Exceptions.RemakesLeft));
        Assert.NotNull(delivered.Exceptions.RemakeAllowedUntilUtc);
        Assert.Equal(0, (await OwedAsync(tailor)).OwedMinor);

        // A fit remake: a rider takes the garment back, and its arrival restarts the sewing. The tailor can't skip that.
        await MoveAsync(customer, orderId, "Rework", reason: "The sleeves are too short for my measurements");
        Assert.Equal(HttpStatusCode.Conflict, (await tailor.Http.PostAsJsonAsync(
            $"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Sewing", null, null))).StatusCode);
        await AcceptAsync(rider);
        Assert.Equal("Return", (await ActiveTripAsync(rider, orderId)).Kind);
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        var back = await TimelineAsync(customer, orderId);
        Assert.Equal(("Sewing", "Rider", 1), (back.Status, back.Events[^1].Actor, back.Exceptions!.RemakesUsed));

        // The return trip is the tailor's cost: TailorFit pays the rider, and the tailor owes it.
        var returnTripId = LastTripId(await TrackingAsync(customer, orderId), "Return");
        var returnPay = (await MoneyAsync(orderId)).Payouts!.Single(p => p.TripId == returnTripId);
        Assert.Equal(returnPay.AmountMinor, (await OwedAsync(tailor)).OwedMinor);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Rider trip charged to you");

        await MoveAsync(tailor, orderId, "FittingQC");
        await TestOrders.MarkReadyAsync(api, tailor, orderId);
        await DeliverWithRiderAsync(rider, customer, tailor, orderId);
        Assert.Equal(2 * returnPay.AmountMinor, (await OwedAsync(tailor)).OwedMinor);

        // Completing the order settles the debt from the tailor's balance.
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
        var money = await MoneyAsync(orderId);
        Assert.Equal(TailorShare - 2 * returnPay.AmountMinor, money.Payouts!.Where(p => p.Kind == "Tailor").Sum(p => p.AmountMinor));
        var owed = await OwedAsync(tailor);
        Assert.Equal(0, owed.OwedMinor);
        Assert.Contains(owed.Entries, e => e.Kind == "DebtRecovered" && e.AmountMinor == -2 * returnPay.AmountMinor);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Payment released" && n.Body.Contains("towards what you owe"));
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.Detail.Contains(tailor.UserId));
    }

    [Fact]
    public async Task TailorFit_pays_the_remake_trips_once_an_admin_shows_the_scan_was_wrong()
    {
        var (rider, customer, tailor, orderId) = await RemakeBackWithTailorAsync(fromScan: true);
        var charged = (await OwedAsync(tailor)).OwedMinor;
        Assert.True(charged > 0);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Was the body scan wrong?");
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Remake of a scanned order" && n.Body.Contains(orderId));

        // The scan gave a waist of 82 cm, and up to 3 cm off counts as right.
        Assert.Equal(HttpStatusCode.Conflict, (await ScanFaultAsync(admin, orderId, new("waistCm", 85, "Tailor sent photos"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ScanFaultAsync(admin, orderId, new("shoeCm", 85, "Tailor sent photos"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ScanFaultAsync(admin, orderId, new("waistCm", null, "Tailor sent photos"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ScanFaultAsync(admin, orderId, new("waistCm", 90, " "))).StatusCode);
        Assert.Equal(charged, (await OwedAsync(tailor)).OwedMinor);

        var confirmed = await ScanFaultAsync(admin, orderId, new("waistCm", 90, "Tailor sent photos"));
        Assert.True(confirmed.StatusCode == HttpStatusCode.OK, await confirmed.Content.ReadAsStringAsync());
        Assert.Equal(new ScanFaultResponse(orderId, 82, 8, 3, charged), await confirmed.Content.ReadFromJsonAsync<ScanFaultResponse>());
        Assert.Equal(0, (await OwedAsync(tailor)).OwedMinor);
        Assert.NotNull((await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{orderId}"))!.ScanFaultAtUtc);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "The body scan was wrong");

        // Asking again gives nothing back twice, and the redelivery isn't charged either.
        var again = await ScanFaultAsync(admin, orderId, new("waistCm", 90, "Tailor sent photos"));
        Assert.Equal(0, (await again.Content.ReadFromJsonAsync<ScanFaultResponse>())!.GivenBackMinor);
        await FinishRemakeAsync(rider, customer, tailor, orderId);
        Assert.Equal(0, (await OwedAsync(tailor)).OwedMinor);

        var money = await MoneyAsync(orderId);
        Assert.Equal(TailorShare, money.Payouts!.Where(p => p.Kind == "Tailor").Sum(p => p.AmountMinor));
        Assert.Equal(4, money.Payouts!.Count(p => p.Purpose == "TripPay"));
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.Detail.Contains(tailor.UserId));
    }

    [Fact]
    public async Task Remake_trips_already_taken_from_the_tailors_pay_are_paid_back_after_a_wrong_scan()
    {
        var (rider, customer, tailor, orderId) = await RemakeBackWithTailorAsync(fromScan: true);
        await FinishRemakeAsync(rider, customer, tailor, orderId);
        Assert.Equal(0, (await OwedAsync(tailor)).OwedMinor);
        Assert.True((await MoneyAsync(orderId)).Payouts!.Where(p => p.Kind == "Tailor").Sum(p => p.AmountMinor) < TailorShare);

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await ScanFaultAsync(admin, orderId, new("waistCm", 90, "Tailor sent photos"))).StatusCode);

        var money = await MoneyAsync(orderId);
        Assert.Equal(2, money.Payouts!.Count(p => p.Purpose == "TripChargeReturn"));
        Assert.Equal(TailorShare, money.Payouts!.Where(p => p.Kind == "Tailor").Sum(p => p.AmountMinor));
        Assert.Equal(0, (await OwedAsync(tailor)).OwedMinor);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.Detail.Contains(tailor.UserId));
    }

    [Fact]
    public async Task A_remake_of_an_order_without_a_scan_stays_the_tailors_cost()
    {
        var (_, _, tailor, orderId) = await RemakeBackWithTailorAsync(fromScan: false);
        var charged = (await OwedAsync(tailor)).OwedMinor;
        Assert.DoesNotContain(await InboxAsync(tailor), n => n.Title == "Was the body scan wrong?");

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.Conflict, (await ScanFaultAsync(admin, orderId, new("waistCm", 120, "Doesn't fit"))).StatusCode);
        Assert.Equal(charged, (await OwedAsync(tailor)).OwedMinor);
    }

    private static Task<HttpResponseMessage> ScanFaultAsync(TestUserClient admin, string orderId, ConfirmScanFaultRequest request) =>
        admin.Http.PostAsJsonAsync($"/api/admin/orders/{orderId}/scan-fault", request);

    /// <summary>Delivered, sent back by the customer, and carried back to the tailor by a rider: the return trip is booked.</summary>
    private async Task<(TestUserClient Rider, TestUserClient Customer, TestUserClient Tailor, string OrderId)> RemakeBackWithTailorAsync(bool fromScan)
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.03, place.Lng + 0.03);
        var (customer, tailor, orderId) = await PaidOrderAsync(place, withFabric: true, fromScan);
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        await MoveAsync(tailor, orderId, "TimelineIssued", Today.AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, orderId);
        await DeliverWithRiderAsync(rider, customer, tailor, orderId);

        await MoveAsync(customer, orderId, "Rework", reason: "Too tight at the waist");
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        return (rider, customer, tailor, orderId);
    }

    private async Task FinishRemakeAsync(TestUserClient rider, TestUserClient customer, TestUserClient tailor, string orderId)
    {
        await MoveAsync(tailor, orderId, "FittingQC");
        await TestOrders.MarkReadyAsync(api, tailor, orderId);
        await DeliverWithRiderAsync(rider, customer, tailor, orderId);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
    }

    [Fact]
    public async Task A_late_tailor_gets_one_extension_if_the_customer_agrees_then_the_customer_can_cancel_for_a_full_refund()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, tailor, orderId) = await PaidOrderAsync(place, withFabric: true);
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        await MoveAsync(tailor, orderId, "TimelineIssued", Today.AddDays(2));
        await MoveAsync(tailor, orderId, "Cutting");
        Assert.True((await TimelineAsync(tailor, orderId)).Exceptions!.CanRequestExtension);

        // One request, with a reason; the customer decides.
        Assert.Equal(HttpStatusCode.Forbidden, (await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/extension",
            new RequestExtensionRequest(Today.AddDays(5), "x"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/extension",
            new RequestExtensionRequest(Today.AddDays(5), null))).StatusCode);
        var asked = await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/extension", new RequestExtensionRequest(Today.AddDays(5), "Generator broke down"));
        Assert.True(asked.StatusCode == HttpStatusCode.OK, await asked.Content.ReadAsStringAsync());
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Your tailor asks for more time");
        Assert.Equal(HttpStatusCode.BadRequest, (await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/extension/answer", new AnswerExtensionRequest(null))).StatusCode);
        var rejected = await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/extension/answer", new AnswerExtensionRequest(false));
        Assert.Equal(HttpStatusCode.OK, rejected.StatusCode);
        var afterNo = (await rejected.Content.ReadFromJsonAsync<OrderTimelineResponse>())!;
        Assert.Equal((Today.AddDays(2), "Rejected"), (afterNo.CompletionDate!.Value, afterNo.Exceptions!.Extension!.Status));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "New date rejected");
        Assert.Equal(HttpStatusCode.Conflict, (await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/extension",
            new RequestExtensionRequest(Today.AddDays(6), "Please"))).StatusCode);

        // Not cancellable before the date and grace pass; the hourly sweep then marks it late, once.
        Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions",
            new OrderTransitionRequest("Cancelled", "Too slow", null))).StatusCode);
        var later = new DateTimeOffset(Today.AddDays(5).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        Assert.True(await SweepLateAsync(later) >= 1);
        await SweepLateAsync(later.AddHours(1));
        Assert.Single(await InboxAsync(customer), n => n.Title == "Your order is late");
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Order is late");
        var late = await TimelineAsync(customer, orderId);
        Assert.NotNull(late.Exceptions!.LateSinceUtc);
        Assert.Contains("Cancelled", late.NextActions);

        // Cancelled for the late tailor: everything back to the customer, and the tailor owes what was paid out.
        await MoveAsync(customer, orderId, "Cancelled", reason: "It was for a wedding that has passed");
        var money = await MoneyAsync(orderId);
        Assert.Equal(money.TotalMinor, money.Refunds!.Sum(r => r.AmountMinor));
        var advance = money.Payouts!.Single(p => p.Purpose == "TailorAdvance").AmountMinor;
        var fabricTrip = money.Payouts!.Single(p => p.Purpose == "TripPay").AmountMinor;
        Assert.Equal(advance + fabricTrip, (await OwedAsync(tailor)).OwedMinor);
        Assert.True((await TimelineAsync(customer, orderId)).Exceptions!.CancelledForLateTailor);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Order cancelled: you owe TailorFit");

        // A rider brings the fabric home, at the tailor's cost.
        await AcceptAsync(rider);
        Assert.Equal("FabricReturn", (await ActiveTripAsync(rider, orderId)).Kind);
        await TestOrders.AddFabricPhotoAsync(api, tailor, orderId);
        await HandOverAsync(api, rider, tailor, orderId, "pickup");
        var home = await HandOverAsync(api, rider, customer, orderId, "dropoff");
        Assert.Equal("Completed", home.Status);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Fabric returned");
        var owed = (await OwedAsync(tailor)).OwedMinor;
        Assert.Equal(advance + 2 * fabricTrip, owed);
        Assert.Equal(money.TotalMinor, (await MoneyAsync(orderId)).Refunds!.Sum(r => r.AmountMinor));

        // An admin can write some of it off with a reason; the next order's advance settles the rest first.
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync($"/api/admin/tailor-debts/{tailor.UserId}/waive", new WaiveTailorDebtRequest(100_00, " "))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync($"/api/admin/tailor-debts/{tailor.UserId}/waive", new WaiveTailorDebtRequest(owed + 1, "Too much"))).StatusCode);
        var waived = await admin.Http.PostAsJsonAsync($"/api/admin/tailor-debts/{tailor.UserId}/waive", new WaiveTailorDebtRequest(fabricTrip, "Second trip was our routing mistake"));
        Assert.Equal(HttpStatusCode.OK, waived.StatusCode);
        Assert.Equal(advance + fabricTrip, (await waived.Content.ReadFromJsonAsync<TailorDebtResponse>())!.OwedMinor);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Amount owed reduced");
        Assert.Equal(HttpStatusCode.Forbidden, (await tailor.Http.GetAsync($"/api/admin/tailor-debts/{tailor.UserId}")).StatusCode);

        var next = await PlainOrderAsync(tailor);
        await MoveAsync(tailor, next, "TimelineIssued", Today.AddDays(7));
        var nextAdvance = (await MoneyAsync(next)).Ledger.Where(l => l.Account.StartsWith("receivable:")).Sum(l => l.AmountMinor);
        Assert.True(nextAdvance < 0);
        Assert.Equal(advance + fabricTrip + nextAdvance, (await OwedAsync(tailor)).OwedMinor);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.OrderId == next || m.Detail.Contains(tailor.UserId));
    }

    [Fact]
    public async Task A_lost_or_damaged_item_claim_opens_a_ticket_and_puts_the_order_on_hold()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, tailor, orderId) = await PaidOrderAsync(place, withFabric: true);
        await AcceptAsync(rider);

        Assert.Equal(HttpStatusCode.BadRequest, (await ClaimAsync(customer, orderId, new FileClaimRequest("Shoes", "Lost", "Gone"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ClaimAsync(customer, orderId, new FileClaimRequest("Fabric", "Stolen", "Gone"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ClaimAsync(customer, orderId, new FileClaimRequest("Fabric", "Lost", " "))).StatusCode);
        var stranger = await api.CreateClientAsync(TestRoles.Customer);
        Assert.Equal(HttpStatusCode.NotFound, (await ClaimAsync(stranger, orderId, new FileClaimRequest("Fabric", "Lost", "Not mine"))).StatusCode);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await ClaimAsync(admin, orderId, new FileClaimRequest("Fabric", "Lost", "Admin"))).StatusCode);

        // The rider on the trip can report it too.
        var filed = await ClaimAsync(rider, orderId, new FileClaimRequest("fabric", "damaged", "The bag tore in the rain and the fabric got wet."));
        Assert.True(filed.StatusCode == HttpStatusCode.Created, await filed.Content.ReadAsStringAsync());
        var claim = (await filed.Content.ReadFromJsonAsync<ClaimResponse>())!;
        Assert.Equal((orderId, "Disputed"), (claim.OrderId, claim.OrderStatus));
        var timeline = await TimelineAsync(customer, orderId);
        Assert.Equal(("Disputed", "System"), (timeline.Status, timeline.Events[^1].Actor));
        Assert.Contains(claim.TicketId, timeline.Events[^1].Reason);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Order disputed" && n.Body.Contains(orderId));

        var ticket = (await admin.Http.GetFromJsonAsync<AdminTicketResponse>($"/api/admin/support/tickets/{claim.TicketId}"))!;
        Assert.Equal((rider.UserId, "Rider", orderId), (ticket.Requester.UserId, ticket.Requester.Role, ticket.OrderId));
        Assert.Contains("Fabric damaged", ticket.Subject);

        // A second claim on the held order just adds a ticket.
        var second = await ClaimAsync(tailor, orderId, new FileClaimRequest("Fabric", "Lost", "Never arrived."));
        Assert.Equal(HttpStatusCode.Created, second.StatusCode);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Claim on a disputed order");
    }

    private static readonly DateOnly Today = DateOnly.FromDateTime(DateTime.UtcNow);

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> PaidOrderAsync(
        (double Lat, double Lng) place, bool withFabric, bool fromScan = false)
    {
        var (tailor, design) = await PublishedDesignAsync(api, Price, place.Lat + 0.03, place.Lng + 0.03);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var at = new OrderAddressDto("Home", "Exceptionville", "Lagos", "NG", null, "+2348012345678", null, place.Lat, place.Lng);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, fromScan ? await ScannedVersionAsync(customer) : await MeasurementVersionAsync(customer), at, withFabric ? at with { Line = "Fabric market" } : null, null,
            AcceptCancellationTerms: true));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var orderId = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;
        await MoveAsync(tailor, orderId, "Accepted");
        await PayAsync(customer, orderId);
        Assert.Equal(withFabric ? "MaterialPickup" : "Paid", (await TimelineAsync(customer, orderId)).Status);
        return (customer, tailor, orderId);
    }

    private async Task<string> ScannedVersionAsync(TestUserClient customer)
    {
        await customer.GrantBodyScanConsentAsync();
        await ScanConsistencyTests.CompletedScanAsync(api, customer, ScanConsistencyTests.Body);
        return (await customer.Http.GetFromJsonAsync<List<MeasurementSetSummary>>("/api/measurements/sets"))!.Single().Current.VersionId;
    }

    /// <summary>An order for this tailor with no rider trips, paid through the fake Paystack.</summary>
    private async Task<string> PlainOrderAsync(TestUserClient tailor)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var order = Unit.OrderTransitionTests.Place("Exception kaftan", Price, false, customer.UserId, tailor.UserId, DateTimeOffset.UtcNow);
        using (var scope = api.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            orders.Add(order);
            Assert.True(await orders.TrySaveChangesAsync());
        }
        await MoveAsync(tailor, order.Id, "Accepted");
        await PayAsync(customer, order.Id);
        return order.Id;
    }

    private async Task PayAsync(TestUserClient customer, string orderId)
    {
        var checkout = await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null);
        Assert.True(checkout.StatusCode == HttpStatusCode.Created, await checkout.Content.ReadAsStringAsync());
        var reference = (await checkout.Content.ReadFromJsonAsync<PaymentCheckoutResponse>())!.Reference;
        api.Paystack.Complete(reference);
        var body = FakePaystack.ChargeSuccess(reference);
        var webhook = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        webhook.Content.Headers.ContentType = new("application/json");
        webhook.Headers.Add("x-paystack-signature", FakePaystack.Sign(body));
        Assert.Equal(HttpStatusCode.OK, (await api.CreateAnonymousClient().SendAsync(webhook)).StatusCode);
    }

    private async Task DeliverWithRiderAsync(TestUserClient rider, TestUserClient customer, TestUserClient tailor, string orderId)
    {
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, tailor, orderId, "pickup");
        await HandOverAsync(api, rider, customer, orderId, "dropoff");
        Assert.Equal("Delivered", (await TimelineAsync(customer, orderId)).Status);
    }

    private async Task<int> SweepLateAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<LateOrderSweep>().RunAsync(now);
    }

    private static string LastTripId(OrderTrackingResponse tracking, string kind) => tracking.Trips.Last(t => t.Kind == kind).TripId;

    private static Task<HttpResponseMessage> ReportAsync(TestUserClient rider, string tripId, double lat, double lng) =>
        rider.Http.PostAsJsonAsync($"/api/riders/me/trips/{tripId}/customer-unavailable", new CustomerUnavailableRequest(lat, lng, "Rang the bell twice"));

    private static Task<HttpResponseMessage> ClaimAsync(TestUserClient who, string orderId, FileClaimRequest request) =>
        who.Http.PostAsJsonAsync($"/api/orders/{orderId}/claims", request);

    private static async Task AcceptAsync(TestUserClient rider)
    {
        List<RiderTripOfferResponse>? offers = null;
        // The planner offers straight away, but the dispatch worker may be mid-search; give it a moment.
        for (var i = 0; i < 20 && offers is not { Count: > 0 }; i++)
        {
            offers = await rider.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers");
            if (offers is not { Count: > 0 }) await Task.Delay(250);
        }
        var accepted = await rider.Http.PostAsync($"/api/riders/me/offers/{Assert.Single(offers!).OfferId}/accept", null);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, DateOnly? completionDate = null, string? reason = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, reason, completionDate));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{to}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

    private static async Task<OrderTrackingResponse> TrackingAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTrackingResponse>($"/api/orders/{orderId}/tracking"))!;

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;

    private static async Task<TailorDebtResponse> OwedAsync(TestUserClient tailor) =>
        (await tailor.Http.GetFromJsonAsync<TailorDebtResponse>("/api/payouts/me/owed"))!;

    private async Task<OrderMoneyResponse> MoneyAsync(string orderId)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<OrderMoneyResponse>($"/api/admin/payments/orders/{orderId}"))!;
    }

    private async Task<ReconciliationReport> ReconcileAsync()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<ReconciliationReport>("/api/admin/payments/reconciliation"))!;
    }
}
