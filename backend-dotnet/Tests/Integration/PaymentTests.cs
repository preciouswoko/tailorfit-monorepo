using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Paystack checkout, signed webhooks, the ledger, escrow and reconciliation (T16).</summary>
[Collection(IntegrationCollection.Name)]
public class PaymentTests(TailorFitApiFactory api)
{
    private const long Price = 75_000_00;
    private static readonly long Total = Unit.OrderTransitionTests.ChargesFor(Price, false).TotalMinor;
    private static readonly long Tax = Unit.OrderTransitionTests.ChargesFor(Price, false).TaxMinor;
    private static readonly long Held = Total - Tax;

    [Fact]
    public async Task A_verified_payment_puts_the_price_in_escrow_and_marks_the_order_paid()
    {
        var (customer, _, orderId) = await AcceptedOrderAsync();

        var checkout = await StartAsync(customer, orderId);
        Assert.Equal(Total, checkout.AmountMinor);
        Assert.Equal(Tax, checkout.TaxMinor);
        Assert.Equal("paystack", checkout.Provider);
        Assert.StartsWith("https://checkout.paystack.test/", checkout.AuthorizationUrl);
        Assert.Equal(Total, api.Paystack.Find(checkout.Reference)!.AmountMinor);

        api.Paystack.Complete(checkout.Reference);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);

        Assert.Equal("Paid", (await TimelineAsync(customer, orderId)).Status);
        // Gross in, VAT recorded on its own, the rest held for the order.
        var money = await MoneyAsync(orderId);
        Assert.Equal(Held, money.EscrowBalanceMinor);
        Assert.Equal(Total, money.TotalMinor);
        Assert.Equal("Succeeded", Assert.Single(money.Payments).Status);
        Assert.Equal(3, money.Ledger.Count);
        Assert.Equal(0, money.Ledger.Sum(e => e.AmountMinor));
        Assert.Contains(money.Ledger, e => e.Account == "clearing:paystack" && e.AmountMinor == Total);
        Assert.Contains(money.Ledger, e => e.Account == $"escrow:{orderId}" && e.AmountMinor == -Held);
        Assert.Contains(money.Ledger, e => e.Account == "tax:vat:ng" && e.AmountMinor == -Tax);

        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId);
        var inbox = await customer.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(inbox!, n => n.Title == "Payment received");
    }

    [Fact]
    public async Task Repeated_and_simultaneous_webhooks_capture_the_money_once()
    {
        var (customer, _, orderId) = await AcceptedOrderAsync();
        var checkout = await StartAsync(customer, orderId);
        api.Paystack.Complete(checkout.Reference);
        var body = FakePaystack.ChargeSuccess(checkout.Reference);

        var results = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => WebhookAsync(body)));
        Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(body)).StatusCode);
        var poll = await customer.Http.GetFromJsonAsync<PaymentResponse>($"/api/payments/{checkout.Reference}");
        Assert.Equal("Succeeded", poll!.Status);

        var money = await MoneyAsync(orderId);
        Assert.Equal(Held, money.EscrowBalanceMinor);
        Assert.Equal(3, money.Ledger.Count);
        Assert.Equal(["Placed", "Accepted", "Paid"], (await TimelineAsync(customer, orderId)).Events.Select(e => e.ToStatus));
    }

    [Fact]
    public async Task Webhooks_without_a_valid_signature_change_nothing()
    {
        var (customer, _, orderId) = await AcceptedOrderAsync();
        var checkout = await StartAsync(customer, orderId);
        api.Paystack.Complete(checkout.Reference);
        var body = FakePaystack.ChargeSuccess(checkout.Reference);

        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(body, signature: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(body, signature: "not-hex")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(body, signature: FakePaystack.Sign("{}"u8.ToArray()))).StatusCode);
        var tampered = FakePaystack.ChargeSuccess(checkout.Reference, amountMinor: 5);
        Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(tampered, signature: FakePaystack.Sign(body))).StatusCode);

        Assert.Equal("Accepted", (await TimelineAsync(customer, orderId)).Status);
        Assert.Equal(0, (await MoneyAsync(orderId)).EscrowBalanceMinor);

        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess("TF-unknown"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync("""{"event":"transfer.success","data":{}}"""u8.ToArray())).StatusCode);
    }

    [Fact]
    public async Task The_webhook_body_is_never_trusted_only_what_paystack_reports_on_verify()
    {
        var (customer, _, orderId) = await AcceptedOrderAsync();
        var checkout = await StartAsync(customer, orderId);

        // Signed event says success, but Paystack's verify still says abandoned: nothing is paid.
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference, Total))).StatusCode);
        Assert.Equal("Accepted", (await TimelineAsync(customer, orderId)).Status);

        // The customer returns from checkout after paying; the status check confirms with Paystack.
        api.Paystack.Complete(checkout.Reference);
        var status = await customer.Http.GetFromJsonAsync<PaymentResponse>($"/api/payments/{checkout.Reference}");
        Assert.Equal("Succeeded", status!.Status);
        Assert.Equal("Paid", (await TimelineAsync(customer, orderId)).Status);
    }

    [Fact]
    public async Task A_short_payment_is_refused_and_admins_are_told()
    {
        var (customer, _, orderId) = await AcceptedOrderAsync();
        var checkout = await StartAsync(customer, orderId);
        api.Paystack.Complete(checkout.Reference, amountMinor: 100);

        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);

        var payment = await customer.Http.GetFromJsonAsync<PaymentResponse>($"/api/payments/{checkout.Reference}");
        Assert.Equal("Failed", payment!.Status);
        Assert.Equal("Accepted", (await TimelineAsync(customer, orderId)).Status);
        Assert.Equal(0, (await MoneyAsync(orderId)).EscrowBalanceMinor);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var inbox = await admin.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(inbox!, n => n.Title == "Payment amount mismatch" && n.Body.Contains(checkout.Reference));
    }

    [Fact]
    public async Task Only_the_customer_pays_and_only_once_the_tailor_accepts()
    {
        var (customer, tailor, orderId) = await PlacedOrderAsync();
        var otherCustomer = await api.CreateClientAsync(TestRoles.Customer);

        Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherCustomer.Http.PostAsync($"/api/orders/{orderId}/payments", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tailor.Http.PostAsync($"/api/orders/{orderId}/payments", null)).StatusCode);

        await MoveAsync(tailor, orderId, "Accepted");
        var checkout = await StartAsync(customer, orderId);
        Assert.Equal(HttpStatusCode.NotFound, (await otherCustomer.Http.GetAsync($"/api/payments/{checkout.Reference}")).StatusCode);

        api.Paystack.Complete(checkout.Reference);
        await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference));
        Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null)).StatusCode);

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.GetAsync($"/api/payments/{checkout.Reference}")).StatusCode);
    }

    [Fact]
    public async Task Money_for_an_order_cancelled_meanwhile_stays_in_escrow_and_shows_as_a_refund_due()
    {
        var (customer, _, orderId) = await AcceptedOrderAsync();
        var checkout = await StartAsync(customer, orderId);
        await MoveAsync(customer, orderId, "Cancelled", "Found another tailor");

        api.Paystack.Complete(checkout.Reference);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);

        Assert.Equal("Cancelled", (await TimelineAsync(customer, orderId)).Status);
        Assert.Equal(Held, (await MoneyAsync(orderId)).EscrowBalanceMinor);
        var refund = Assert.Single((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId);
        Assert.Equal("RefundDue", refund.Kind);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> PlacedOrderAsync()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var order = Unit.OrderTransitionTests.Place("Paid agbada", Price, false, customer.UserId, tailor.UserId, DateTimeOffset.UtcNow);
        using var scope = api.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        orders.Add(order);
        Assert.True(await orders.TrySaveChangesAsync());
        return (customer, tailor, order.Id);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> AcceptedOrderAsync()
    {
        var placed = await PlacedOrderAsync();
        await MoveAsync(placed.Tailor, placed.OrderId, "Accepted");
        return placed;
    }

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, string? reason = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, reason, null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<PaymentCheckoutResponse> StartAsync(TestUserClient customer, string orderId)
    {
        var response = await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PaymentCheckoutResponse>())!;
    }

    private Task<HttpResponseMessage> WebhookAsync(byte[] body) => WebhookAsync(body, FakePaystack.Sign(body));

    private Task<HttpResponseMessage> WebhookAsync(byte[] body, string? signature)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        if (signature is not null) request.Headers.Add("x-paystack-signature", signature);
        return api.CreateAnonymousClient().SendAsync(request);
    }

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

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
