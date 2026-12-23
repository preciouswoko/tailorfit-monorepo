using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Wishlists.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Customers save designs, share the list, and people without an account pay for items.</summary>
[Collection(IntegrationCollection.Name)]
public class WishlistTests(TailorFitApiFactory api)
{
    private static readonly OrderAddressDto Home = new("12 Admiralty Way", "Lekki", "Lagos", "NG", null, "+2348012345678", "Blue gate", 6.4474, 3.4720);
    private static readonly PayWishlistItemRequest Ada = new("Ada Obi", "ada.obi@integration.test");

    [Fact]
    public async Task A_customer_saves_and_removes_designs_and_only_they_see_the_list()
    {
        var (_, design) = await CheckoutTests.PublishedDesignAsync(api, 45_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        Assert.Empty((await WishlistAsync(customer)).Items);

        await SaveAsync(customer, design.DesignId);
        var item = Assert.Single((await SaveAsync(customer, design.DesignId)).Items);
        Assert.Equal(design.Title, item.Title);
        Assert.Equal(45_000_00, item.PriceMinor);
        Assert.Equal("NeedsDetails", item.Status);
        Assert.NotNull(item.CoverPhotoUrl);
        Assert.Null(item.AmountToPayMinor);

        Assert.Empty((await WishlistAsync(await api.CreateClientAsync(TestRoles.Customer))).Items);
        Assert.Equal(HttpStatusCode.NotFound, (await customer.Http.PostAsJsonAsync("/api/wishlist/items", new AddWishlistItemRequest("DSN-NOPE"))).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await customer.Http.DeleteAsync($"/api/wishlist/items/{design.DesignId}")).StatusCode);
        Assert.Empty((await WishlistAsync(customer)).Items);
    }

    [Fact]
    public async Task A_shared_link_shows_the_list_without_private_details_until_it_is_turned_off()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync("/api/wishlist/share", null)).StatusCode);

        var (tailor, design) = await CheckoutTests.PublishedDesignAsync(api, 30_000_00);
        await SaveAsync(customer, design.DesignId);
        var orderId = await OrderAsync(customer, design);
        await AcceptAsync(tailor, orderId);
        var token = await ShareAsync(customer);
        Assert.Equal(token, await ShareAsync(customer));

        var visitor = api.CreateAnonymousClient();
        var body = await visitor.GetStringAsync($"/api/shared-wishlists/{token}");
        foreach (var secret in new[] { orderId, customer.UserId, "Admiralty", "+234", "Test Customer", "measurement" })
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        var shared = await visitor.GetFromJsonAsync<SharedWishlistResponse>($"/api/shared-wishlists/{token}");
        Assert.Equal("Test", shared!.OwnerFirstName);
        Assert.Equal(design.Title, Assert.Single(shared.Items).Title);

        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync("/api/shared-wishlists/wrong")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await customer.Http.DeleteAsync("/api/wishlist/share")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/shared-wishlists/{token}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PayAsync(token, design.DesignId, Ada)).StatusCode);
        Assert.Null((await WishlistAsync(customer)).ShareUrl);
        Assert.NotEqual(token, await ShareAsync(customer));
    }

    [Fact]
    public async Task Someone_without_an_account_pays_and_the_order_is_funded()
    {
        var (tailor, design) = await CheckoutTests.PublishedDesignAsync(api, 60_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await SaveAsync(customer, design.DesignId);
        var token = await ShareAsync(customer);

        // Not ordered, then waiting for the tailor: nobody can pay yet.
        Assert.Equal(HttpStatusCode.Conflict, (await PayAsync(token, design.DesignId, Ada)).StatusCode);
        var orderId = await OrderAsync(customer, design);
        Assert.Equal("WaitingForTailor", (await SharedItemAsync(token)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await PayAsync(token, design.DesignId, Ada)).StatusCode);

        await AcceptAsync(tailor, orderId);
        var order = await customer.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{orderId}");
        var ready = await SharedItemAsync(token);
        Assert.Equal("ReadyToPay", ready.Status);
        Assert.Equal(order!.Charges!.TotalMinor, ready.AmountToPayMinor);

        Assert.Equal(HttpStatusCode.BadRequest, (await PayAsync(token, design.DesignId, new("Ada", "nope"))).StatusCode);
        var checkout = await StartAsync(token, design.DesignId);
        Assert.Equal(order.Charges.TotalMinor, checkout.AmountMinor);
        Assert.Equal(Ada.PayerEmail, api.Paystack.Find(checkout.Reference)!.Email);
        Assert.Equal("Pending", (await PaymentAsync(token, checkout.Reference))!.Status);

        api.Paystack.Complete(checkout.Reference);
        Assert.Equal("Succeeded", (await PaymentAsync(token, checkout.Reference))!.Status);

        Assert.Equal("Paid", (await SharedItemAsync(token)).Status);
        Assert.Equal(HttpStatusCode.Conflict, (await PayAsync(token, design.DesignId, Ada)).StatusCode);
        var money = await MoneyAsync(orderId);
        Assert.Equal(order.Charges.TotalMinor - order.Charges.TaxMinor, money.EscrowBalanceMinor);
        Assert.Equal(Ada.PayerName, Assert.Single(money.Payments).PaidByName);
        var inbox = await customer.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me");
        Assert.Contains(inbox!, n => n.Title == "Someone paid for you" && n.Body.StartsWith("Ada Obi paid") && n.OrderId == orderId);
    }

    [Theory]
    [InlineData("2026-12-05T10:00:00.000Z", "2026-12-05T10:01:00.000Z")]
    [InlineData("2026-12-05T10:01:00.000Z", "2026-12-05T10:00:00.000Z")]
    public async Task When_two_people_pay_for_the_same_item_the_later_payment_is_refunded_in_any_order(string settlesFirstPaidAt, string settlesSecondPaidAt)
    {
        var (tailor, design) = await CheckoutTests.PublishedDesignAsync(api, 20_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await SaveAsync(customer, design.DesignId);
        var token = await ShareAsync(customer);
        var orderId = await OrderAsync(customer, design);
        await AcceptAsync(tailor, orderId);
        var first = await StartAsync(token, design.DesignId);
        var second = await StartAsync(token, design.DesignId);

        api.Paystack.Complete(first.Reference, paidAt: settlesFirstPaidAt);
        await PaymentAsync(token, first.Reference);
        api.Paystack.Complete(second.Reference, paidAt: settlesSecondPaidAt);
        await PaymentAsync(token, second.Reference);

        var money = await MoneyAsync(orderId);
        var refund = Assert.Single(money.Refunds!);
        var later = string.CompareOrdinal(settlesFirstPaidAt, settlesSecondPaidAt) > 0 ? first : second;
        Assert.Equal(later.Reference, refund.PaymentReference);
        Assert.Equal(later.AmountMinor, refund.AmountMinor);
    }

    [Fact]
    public async Task A_link_reads_only_its_own_owners_guest_payments()
    {
        var (tailor, design) = await CheckoutTests.PublishedDesignAsync(api, 25_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await SaveAsync(customer, design.DesignId);
        var token = await ShareAsync(customer);
        var orderId = await OrderAsync(customer, design);
        await AcceptAsync(tailor, orderId);
        var guest = await StartAsync(token, design.DesignId);
        var own = await (await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null)).Content.ReadFromJsonAsync<PaymentCheckoutResponse>();

        var other = await api.CreateClientAsync(TestRoles.Customer);
        await SaveAsync(other, design.DesignId);
        var otherToken = await ShareAsync(other);

        var visitor = api.CreateAnonymousClient();
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/shared-wishlists/{otherToken}/payments/{guest.Reference}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/shared-wishlists/{token}/payments/{own!.Reference}")).StatusCode);
    }

    [Fact]
    public async Task A_declined_order_puts_the_item_back_to_needing_details()
    {
        var (tailor, design) = await CheckoutTests.PublishedDesignAsync(api, 25_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        await SaveAsync(customer, design.DesignId);
        var orderId = await OrderAsync(customer, design);

        await MoveAsync(tailor, orderId, "Cancelled", "Fully booked");

        var item = Assert.Single((await WishlistAsync(customer)).Items);
        Assert.Equal("NeedsDetails", item.Status);
        Assert.Null(item.OrderId);
    }

    private static async Task<WishlistResponse> WishlistAsync(TestUserClient customer) =>
        (await customer.Http.GetFromJsonAsync<WishlistResponse>("/api/wishlist"))!;

    private static async Task<WishlistResponse> SaveAsync(TestUserClient customer, string designId)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/wishlist/items", new AddWishlistItemRequest(designId));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<WishlistResponse>())!;
    }

    private static async Task<string> ShareAsync(TestUserClient customer)
    {
        var response = await customer.Http.PostAsync("/api/wishlist/share", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var url = (await response.Content.ReadFromJsonAsync<WishlistResponse>())!.ShareUrl!;
        Assert.StartsWith($"{TailorFitApiFactory.WishlistLinkBase}/", url);
        return url.Split('/')[^1];
    }

    private static async Task<string> OrderAsync(TestUserClient customer, DesignResponse design)
    {
        var request = new PlaceOrderRequest(
            design.DesignId, await CheckoutTests.MeasurementVersionAsync(customer), Home, Home with { Line = "Balogun market" }, null,
            AcceptCancellationTerms: true);
        var response = await customer.Http.PostAsJsonAsync("/api/orders", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;
    }

    private static Task AcceptAsync(TestUserClient tailor, string orderId) => MoveAsync(tailor, orderId, "Accepted");

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, string? reason = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, reason, null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private async Task<SharedWishlistItemResponse> SharedItemAsync(string token) =>
        Assert.Single((await api.CreateAnonymousClient().GetFromJsonAsync<SharedWishlistResponse>($"/api/shared-wishlists/{token}"))!.Items);

    private Task<HttpResponseMessage> PayAsync(string token, string designId, PayWishlistItemRequest request) =>
        api.CreateAnonymousClient().PostAsJsonAsync($"/api/shared-wishlists/{token}/items/{designId}/payments", request);

    private async Task<WishlistCheckoutResponse> StartAsync(string token, string designId)
    {
        var response = await PayAsync(token, designId, Ada);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<WishlistCheckoutResponse>())!;
    }

    private Task<WishlistPaymentResponse?> PaymentAsync(string token, string reference) =>
        api.CreateAnonymousClient().GetFromJsonAsync<WishlistPaymentResponse>($"/api/shared-wishlists/{token}/payments/{reference}");

    private async Task<OrderMoneyResponse> MoneyAsync(string orderId)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<OrderMoneyResponse>($"/api/admin/payments/orders/{orderId}"))!;
    }
}
