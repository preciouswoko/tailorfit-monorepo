using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Tailors and riders accept the fabric liability agreement ("I accept"); an admin invoices whoever damaged or lost
/// the fabric, from the handover records, and records what they pay.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class FabricInvoiceTests(TailorFitApiFactory api)
{
    private const long Price = 60_000_00;

    [Theory]
    [InlineData("Tailor")]
    [InlineData("Rider")]
    public async Task Tailors_and_riders_cannot_sign_up_without_accepting_the_fabric_agreement(string role)
    {
        var terms = await api.TermsForAsync(role);
        Assert.Contains(terms, t => t.Kind == "FabricLiability");
        var client = api.CreateAnonymousClient();

        var without = await client.PostAsJsonAsync("/api/auth/register", Register(role, terms.Where(t => t.Kind != "FabricLiability").ToList()));
        var with = await client.PostAsJsonAsync("/api/auth/register", Register(role, terms));

        Assert.Equal(HttpStatusCode.BadRequest, without.StatusCode);
        Assert.Contains("FabricLiability", await without.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, with.StatusCode);
    }

    [Fact]
    public async Task The_agreement_is_real_text_customers_never_accept_it()
    {
        var documents = await api.CreateAnonymousClient().GetFromJsonAsync<List<LegalDocumentResponse>>(
            "/api/legal/documents/current?role=Rider");
        var agreement = Assert.Single(documents!, d => d.Kind == "FabricLiability");
        Assert.False(agreement.IsPlaceholder);
        Assert.Contains("you pay", agreement.Body);
        Assert.DoesNotContain(await api.TermsForAsync("Customer"), t => t.Kind == "FabricLiability");
    }

    [Fact]
    public async Task An_admin_invoices_the_tailor_who_damaged_the_fabric_and_records_what_they_pay()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId) = await PaidOrderAsync(tailor);
        await MoveAsync(tailor, orderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));

        Assert.Equal(HttpStatusCode.Conflict, (await IssueAsync(admin, orderId, "Tailor", null, 15_000_00)).StatusCode);
        await MoveAsync(customer, orderId, "Disputed", reason: "The tailor burnt my lace");

        Assert.Equal(HttpStatusCode.BadRequest, (await IssueAsync(admin, orderId, "Customer", null, 15_000_00)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await IssueAsync(admin, orderId, "Rider", null, 15_000_00)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await IssueAsync(admin, orderId, "Tailor", null, 0)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await IssueAsync(admin, orderId, "Tailor", null, 15_000_00, reason: " ")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await IssueAsync(admin, "ORD-NOPE", "Tailor", null, 15_000_00)).StatusCode);

        var issued = await IssueAsync(admin, orderId, "Tailor", null, 15_000_00);
        Assert.True(issued.StatusCode == HttpStatusCode.Created, await issued.Content.ReadAsStringAsync());
        var invoice = (await issued.Content.ReadFromJsonAsync<FabricInvoiceResponse>())!;
        var agreement = Assert.Single(await api.TermsForAsync("Tailor"), t => t.Kind == "FabricLiability");
        Assert.Equal(("Tailor", tailor.UserId, "Unpaid", 15_000_00L, 15_000_00L), (invoice.LiableParty, invoice.UserId, invoice.Status, invoice.AmountMinor, invoice.OutstandingMinor));
        Assert.Equal(agreement.Version, invoice.AgreementVersion);
        Assert.InRange(invoice.DueAtUtc - invoice.IssuedAtUtc, TimeSpan.FromDays(14) - TimeSpan.FromSeconds(1), TimeSpan.FromDays(14) + TimeSpan.FromSeconds(1));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Fabric damage invoice" && n.Body.Contains(invoice.InvoiceId));

        // Clicking again never bills them twice.
        Assert.Equal(HttpStatusCode.Conflict, (await IssueAsync(admin, orderId, "Tailor", null, 15_000_00)).StatusCode);

        var mine = await tailor.Http.GetFromJsonAsync<PagedResponse<FabricInvoiceResponse>>("/api/payouts/fabric-invoices");
        Assert.Equal(invoice.InvoiceId, Assert.Single(mine!.Items).InvoiceId);
        var custody = await admin.Http.GetFromJsonAsync<FabricCustodyResponse>($"/api/admin/orders/{orderId}/fabric-custody");
        Assert.Equal((tailor.UserId, "Disputed"), (custody!.TailorUserId, custody.OrderStatus));
        Assert.Equal(invoice.InvoiceId, Assert.Single(custody.Invoices).InvoiceId);

        // Nothing comes out of their payouts: the advance stays as it was.
        var payouts = await tailor.Http.GetFromJsonAsync<PagedResponse<PayoutResponse>>("/api/payouts/me");
        Assert.All(payouts!.Items, p => Assert.NotEqual(0, p.AmountMinor));

        var part = await PayAsync(admin, invoice.InvoiceId, 5_000_00, "TRF-001");
        Assert.Equal(("Unpaid", 5_000_00L, 10_000_00L), (part.Status, part.PaidMinor, part.OutstandingMinor));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync($"/api/admin/fabric-invoices/{invoice.InvoiceId}/payments",
            new RecordFabricInvoicePaymentRequest(10_000_01, "TRF-002"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync($"/api/admin/fabric-invoices/{invoice.InvoiceId}/payments",
            new RecordFabricInvoicePaymentRequest(1_00, " "))).StatusCode);
        var paid = await PayAsync(admin, invoice.InvoiceId, 10_000_00, "TRF-002");
        Assert.Equal(("Paid", 0L, "TRF-002"), (paid.Status, paid.OutstandingMinor, paid.PaymentReference));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Fabric invoice payment received" && n.Body.Contains("fully paid"));
        Assert.Equal(HttpStatusCode.Conflict, (await WaiveAsync(admin, invoice.InvoiceId)).StatusCode);

        var list = await admin.Http.GetFromJsonAsync<PagedResponse<FabricInvoiceResponse>>($"/api/admin/fabric-invoices?orderId={orderId}&status=Paid");
        Assert.Single(list!.Items);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/fabric-invoices?status=Lost")).StatusCode);
        var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>(
            $"/api/admin/audit?subjectType=FabricInvoice&subjectId={invoice.InvoiceId}");
        Assert.Equal(
            [AuditActions.FabricInvoiceIssued, AuditActions.FabricInvoicePaymentRecorded, AuditActions.FabricInvoicePaymentRecorded],
            audit!.Items.Select(e => e.Action).Order());
    }

    [Fact]
    public async Task A_waived_invoice_owes_nothing_and_a_corrected_one_can_be_issued()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId) = await PaidOrderAsync(tailor);
        await MoveAsync(tailor, orderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        await MoveAsync(customer, orderId, "Disputed", reason: "Fabric is stained");

        var first = (await (await IssueAsync(admin, orderId, "Tailor", null, 30_000_00)).Content.ReadFromJsonAsync<FabricInvoiceResponse>())!;
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(
            $"/api/admin/fabric-invoices/{first.InvoiceId}/waive", new PayoutActionRequest(""))).StatusCode);
        var waived = await WaiveAsync(admin, first.InvoiceId);
        Assert.Equal(HttpStatusCode.OK, waived.StatusCode);
        var body = (await waived.Content.ReadFromJsonAsync<FabricInvoiceResponse>())!;
        Assert.Equal(("Waived", 0L), (body.Status, body.OutstandingMinor));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Fabric invoice cancelled");

        Assert.Equal(HttpStatusCode.Created, (await IssueAsync(admin, orderId, "Tailor", null, 12_000_00, dueInDays: 30)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await IssueAsync(admin, orderId, "Tailor", null, 1_00, dueInDays: 91)).StatusCode);
    }

    [Fact]
    public async Task The_rider_who_collected_the_fabric_is_invoiced_for_the_trip_they_held_it_on()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        // A spot on the map no other test uses, so no other test's rider takes the offer.
        var place = (Lat: 55.5, Lng: -150.5);
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat, place.Lng);
        var (tailor, design) = await PublishedDesignAsync(api, Price, place.Lat + 0.03, place.Lng + 0.03);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var at = new OrderAddressDto("Home", "Fabricville", "Lagos", "NG", null, "+2348012345678", null, place.Lat, place.Lng);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders",
            new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), at, at with { Line = "Fabric market" }, null, AcceptCancellationTerms: true));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var orderId = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;
        await MoveAsync(tailor, orderId, "Accepted");
        await PayOrderAsync(customer, orderId);

        var offers = await rider.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers");
        Assert.Equal(HttpStatusCode.OK, (await rider.Http.PostAsync($"/api/riders/me/offers/{Assert.Single(offers!).OfferId}/accept", null)).StatusCode);
        var trip = await TestHandovers.HandOverAsync(api, rider, customer, orderId, "pickup");
        await MoveAsync(customer, orderId, "Disputed", reason: "The rider never delivered my fabric");

        var custody = await admin.Http.GetFromJsonAsync<FabricCustodyResponse>($"/api/admin/orders/{orderId}/fabric-custody");
        var run = Assert.Single(custody!.Trips);
        Assert.Equal((trip.TripId, "MaterialPickup", rider.UserId), (run.TripId, run.Kind, run.RiderUserId));
        Assert.NotNull(run.PickedUpAtUtc);
        Assert.Null(run.DroppedOffAtUtc);

        // The fabric never reached the tailor, so they can't be blamed for it.
        Assert.Equal(HttpStatusCode.Conflict, (await IssueAsync(admin, orderId, "Tailor", null, 20_000_00)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await IssueAsync(admin, orderId, "Rider", "LEG-NOT-HERE", 20_000_00)).StatusCode);

        var issued = await IssueAsync(admin, orderId, "Rider", trip.TripId, 20_000_00);
        Assert.True(issued.StatusCode == HttpStatusCode.Created, await issued.Content.ReadAsStringAsync());
        var invoice = (await issued.Content.ReadFromJsonAsync<FabricInvoiceResponse>())!;
        Assert.Equal(("Rider", rider.UserId, trip.TripId), (invoice.LiableParty, invoice.UserId, invoice.TripId));
        Assert.Contains(await InboxAsync(rider), n => n.Title == "Fabric damage invoice");
        Assert.Single((await rider.Http.GetFromJsonAsync<PagedResponse<FabricInvoiceResponse>>("/api/payouts/fabric-invoices"))!.Items);
    }

    private static RegisterRequest Register(string role, IReadOnlyList<TermsReference> terms) =>
        new($"fabric-{Guid.NewGuid():N}@integration.test", "Fabric-Password-1", $"Fabric {role}", role, null, terms);

    private static Task<HttpResponseMessage> IssueAsync(
        TestUserClient admin, string orderId, string party, string? tripId, long amount, string reason = "Fabric damaged while in their care", int? dueInDays = null) =>
        admin.Http.PostAsJsonAsync($"/api/admin/orders/{orderId}/fabric-invoices", new IssueFabricInvoiceRequest(party, tripId, amount, reason, dueInDays));

    private static async Task<FabricInvoiceResponse> PayAsync(TestUserClient admin, string invoiceId, long amount, string reference)
    {
        var response = await admin.Http.PostAsJsonAsync($"/api/admin/fabric-invoices/{invoiceId}/payments", new RecordFabricInvoicePaymentRequest(amount, reference));
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<FabricInvoiceResponse>())!;
    }

    private static Task<HttpResponseMessage> WaiveAsync(TestUserClient admin, string invoiceId) =>
        admin.Http.PostAsJsonAsync($"/api/admin/fabric-invoices/{invoiceId}/waive", new PayoutActionRequest("Customer withdrew the complaint"));

    /// <summary>An order paid through the fake Paystack, with no trips (it predates map pins).</summary>
    private async Task<(TestUserClient Customer, string OrderId)> PaidOrderAsync(TestUserClient tailor)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var order = Unit.OrderTransitionTests.Place("Fabric kaftan", Price, false, customer.UserId, tailor.UserId, DateTimeOffset.UtcNow);
        using (var scope = api.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            orders.Add(order);
            Assert.True(await orders.TrySaveChangesAsync());
        }
        await MoveAsync(tailor, order.Id, "Accepted");
        await PayOrderAsync(customer, order.Id);
        return (customer, order.Id);
    }

    private async Task PayOrderAsync(TestUserClient customer, string orderId)
    {
        var started = await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null);
        Assert.True(started.StatusCode == HttpStatusCode.Created, await started.Content.ReadAsStringAsync());
        var checkout = (await started.Content.ReadFromJsonAsync<PaymentCheckoutResponse>())!;
        api.Paystack.Complete(checkout.Reference);
        var body = FakePaystack.ChargeSuccess(checkout.Reference);
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add("x-paystack-signature", FakePaystack.Sign(body));
        Assert.Equal(HttpStatusCode.OK, (await api.CreateAnonymousClient().SendAsync(request)).StatusCode);
    }

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, DateOnly? completionDate = null, string? reason = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, reason, completionDate));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{to}: {await response.Content.ReadAsStringAsync()}");
    }

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;
}
