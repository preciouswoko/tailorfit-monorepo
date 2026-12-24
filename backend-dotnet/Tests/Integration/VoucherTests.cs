using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Discount codes at checkout: TailorFit's from the admin portal and tailors' own. A code is taken with the order, comes
/// back if the order is cancelled, and whoever gave it pays for it.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class VoucherTests(TailorFitApiFactory api)
{
    private const long Price = 40_000_00;

    private static OrderAddressDto Home => new("1 Home Close", "Lekki", null, "NG", null, "+2348012345678", null);

    private static string NewCode() => $"T{Guid.NewGuid():N}"[..12].ToUpperInvariant();

    private static CreateVoucherRequest TenPercent(string code, int? maxUses = null, bool listed = false, long? minOrder = null) =>
        new(code, "Ten percent off", "Percent", 1_000, null, null, minOrder, null, null, maxUses, null, listed, "Launch offer");

    private static CreateTailorVoucherRequest FiveThousandOff(string code, bool listed = false) =>
        new(code, "Thank you for coming back", "Amount", null, 5_000_00, null, null, null, null, null, listed);

    [Fact]
    public async Task A_TailorFit_code_lowers_the_total_is_used_with_the_order_and_comes_back_when_it_is_cancelled()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, design) = await PublishedDesignAsync(api, Price);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var voucher = await IssueAsync(admin, TenPercent(NewCode(), maxUses: 1));
        var request = await RequestAsync(customer, design, voucher.Code.ToLowerInvariant());

        var full = await QuoteAsync(customer, request with { VoucherCode = null });
        var quote = await QuoteAsync(customer, request);
        Assert.Equal(voucher.Code, quote.VoucherCode);
        Assert.Equal(-4_000_00, quote.Lines.Single(l => l.Kind == "Discount").AmountMinor);
        Assert.Equal(full.TotalMinor - 4_000_00, quote.TotalMinor);
        Assert.Equal(quote.TaxMinor, quote.Lines.Sum(l => l.TaxMinor));

        var placed = await PlaceAsync(customer, request);
        Assert.Equivalent(quote, placed.Charges, strict: true);
        Assert.Null((await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}"))!.TailorVoucher);
        await AssertRefusedAsync(customer, request, VoucherMessages.UsedUp);
        var used = await FindAsync(admin, voucher.Code);
        Assert.Equal((1, 4_000_00L), (used.Uses, used.DiscountGivenMinor));

        var cancel = await customer.Http.PostAsJsonAsync($"/api/orders/{placed.OrderId}/transitions", new OrderTransitionRequest("Cancelled", "Changed my mind", null));
        Assert.True(cancel.StatusCode == HttpStatusCode.OK, await cancel.Content.ReadAsStringAsync());
        Assert.Equal(0, (await FindAsync(admin, voucher.Code)).Uses);
        Assert.Equal(quote.TotalMinor, (await QuoteAsync(customer, request)).TotalMinor);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Whoever_gave_the_code_pays_for_it_when_the_order_is_paid_out(bool tailorsCode)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, design) = await PublishedDesignAsync(api, Price);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var code = NewCode();
        if (tailorsCode) await TailorIssueAsync(tailor, FiveThousandOff(code));
        else await IssueAsync(admin, TenPercent(code) with { Kind = "Amount", PercentBps = null, AmountMinor = 5_000_00 });

        var placed = await PlaceAsync(customer, await RequestAsync(customer, design, code));
        var charges = placed.Charges!;
        var garment = charges.Lines.Single(l => l.Kind == "Garment");
        var discount = charges.Lines.Single(l => l.Kind == "Discount");
        var garmentNet = garment.AmountMinor - garment.TaxMinor;
        var discountNet = -(discount.AmountMinor - discount.TaxMinor);
        var share = (long)Math.Round(garmentNet * 0.8m, MidpointRounding.AwayFromZero);
        var seen = (await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}"))!.TailorVoucher;
        Assert.Equal(tailorsCode ? new OrderTailorVoucherResponse(code, 5_000_00) : null, seen);

        await MoveAsync(tailor, placed.OrderId, "Accepted");
        var checkout = await (await customer.Http.PostAsync($"/api/orders/{placed.OrderId}/payments", null)).Content.ReadFromJsonAsync<PaymentCheckoutResponse>();
        Assert.Equal(charges.TotalMinor, checkout!.AmountMinor);
        api.Paystack.Complete(checkout.Reference);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);

        await MoveAsync(tailor, placed.OrderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, placed.OrderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, placed.OrderId);
        await customer.Http.PutAsJsonAsync("/api/customers/me/handover-pin", new HandoverPinSettingRequest(false));
        await MoveAsync(tailor, placed.OrderId, "Delivered");
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{placed.OrderId}/confirm-receipt", null)).StatusCode);

        var money = (await admin.Http.GetFromJsonAsync<OrderMoneyResponse>($"/api/admin/payments/orders/{placed.OrderId}"))!;
        Assert.Equal(0, money.EscrowBalanceMinor);
        Assert.Equal(tailorsCode ? share - discountNet : share, money.Payouts!.Sum(p => p.AmountMinor));
        var revenue = -money.Ledger.Where(e => e.Account == "revenue:platform").Sum(e => e.AmountMinor);
        Assert.Equal(tailorsCode ? garmentNet - share : garmentNet - share - discountNet, revenue);
        var report = (await admin.Http.GetFromJsonAsync<ReconciliationReport>("/api/admin/payments/reconciliation"))!;
        Assert.DoesNotContain(report.Mismatches, m => m.OrderId == placed.OrderId);
    }

    [Fact]
    public async Task A_tailors_code_works_only_with_that_tailor_and_shows_at_their_checkout()
    {
        var (tailor, design) = await PublishedDesignAsync(api, Price);
        var (_, otherDesign) = await PublishedDesignAsync(api, Price);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var listed = await TailorIssueAsync(tailor, FiveThousandOff(NewCode(), listed: true));
        var handedOut = await TailorIssueAsync(tailor, FiveThousandOff(NewCode()));

        Assert.Equal(-5_000_00, (await QuoteAsync(customer, await RequestAsync(customer, design, listed.Code))).Lines.Single(l => l.Kind == "Discount").AmountMinor);
        await AssertRefusedAsync(customer, await RequestAsync(customer, otherDesign, listed.Code), VoucherMessages.OtherTailor);

        var atCheckout = await MineAsync(customer, design.TailorId);
        var offered = Assert.Single(atCheckout, v => v.TailorId == design.TailorId);
        Assert.Equal((listed.Code, "Checkout Atelier"), (offered.Code, offered.TailorName));
        Assert.DoesNotContain(await MineAsync(customer), v => v.TailorId is not null);

        // A code the tailor handed out joins the customer's vouchers once typed in, twice or not.
        foreach (var _ in new[] { 1, 2 })
            Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsJsonAsync("/api/pricing/me/vouchers", new SaveVoucherRequest(handedOut.Code))).StatusCode);
        Assert.Equal(handedOut.Code, Assert.Single(await MineAsync(customer), v => v.TailorId is not null).Code);
        Assert.DoesNotContain(await MineAsync(customer, otherDesign.TailorId), v => v.TailorId is not null);
    }

    [Fact]
    public async Task Tailors_manage_only_their_own_codes_and_admins_can_stop_any()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (other, _) = await PublishedDesignAsync(api, Price);
        var first = await TailorIssueAsync(tailor, FiveThousandOff(NewCode()));
        var second = await TailorIssueAsync(tailor, FiveThousandOff(NewCode()));

        Assert.Equal(HttpStatusCode.Conflict, (await other.Http.PostAsJsonAsync("/api/pricing/me/tailor-vouchers", FiveThousandOff(first.Code))).StatusCode);
        Assert.Empty((await TailorListAsync(other)).Items);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Http.PostAsync($"/api/pricing/me/tailor-vouchers/{first.VoucherId}/stop", null)).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PostAsync($"/api/pricing/me/tailor-vouchers/{first.VoucherId}/stop", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await tailor.Http.PostAsync($"/api/pricing/me/tailor-vouchers/{first.VoucherId}/stop", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsJsonAsync($"/api/admin/pricing/vouchers/{second.VoucherId}/stop", new StopVoucherRequest("Misleading offer"))).StatusCode);
        Assert.All((await TailorListAsync(tailor)).Items, v => Assert.Equal("Stopped", v.State));

        var newTailor = await api.CreateClientAsync(TestRoles.Tailor);
        Assert.Equal(HttpStatusCode.Conflict, (await newTailor.Http.PostAsJsonAsync("/api/pricing/me/tailor-vouchers", FiveThousandOff(NewCode()))).StatusCode);
    }

    [Fact]
    public async Task Codes_that_cannot_be_used_are_refused_with_the_reason()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(api, Price);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var bigOrders = await IssueAsync(admin, TenPercent(NewCode(), minOrder: 50_000_00));
        var listed = await IssueAsync(admin, TenPercent(NewCode(), listed: true));

        await AssertRefusedAsync(customer, await RequestAsync(customer, design, "NO-SUCH-CODE"), VoucherMessages.Unknown);
        await AssertRefusedAsync(customer, await RequestAsync(customer, design, bigOrders.Code), "This voucher works on designs from ₦50,000.");

        Assert.Contains(await MineAsync(customer), v => v.Code == listed.Code);
        await PlaceAsync(customer, await RequestAsync(customer, design, listed.Code));
        await AssertRefusedAsync(customer, await RequestAsync(customer, design, listed.Code), VoucherMessages.AlreadyUsed);
        Assert.DoesNotContain(await MineAsync(customer), v => v.Code == listed.Code);

        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsJsonAsync($"/api/admin/pricing/vouchers/{listed.VoucherId}/stop", new StopVoucherRequest("Over"))).StatusCode);
        var another = await api.CreateClientAsync(TestRoles.Customer);
        await AssertRefusedAsync(another, await RequestAsync(another, design, listed.Code), VoucherMessages.Ended);

        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync("/api/admin/pricing/vouchers", TenPercent(listed.Code))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync("/api/admin/pricing/vouchers", TenPercent(NewCode()) with { Kind = "Free" })).StatusCode);
    }

    [Fact]
    public async Task Expired_codes_leave_the_customers_vouchers_and_are_refused()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, design) = await PublishedDesignAsync(api, Price);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tomorrow = DateTimeOffset.UtcNow.AddDays(1);
        var ours = await IssueAsync(admin, TenPercent(NewCode(), listed: true) with { ExpiresAtUtc = tomorrow });
        var theirs = await TailorIssueAsync(tailor, FiveThousandOff(NewCode(), listed: true) with { ExpiresAtUtc = tomorrow });
        string[] ids = [ours.VoucherId, theirs.VoucherId];
        Assert.Equal(2, (await MineAsync(customer, design.TailorId)).Count(v => ids.Contains(v.VoucherId)));

        using (var scope = api.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
            await db.Set<Voucher>().Where(v => ids.Contains(v.Id))
                .ExecuteUpdateAsync(set => set.SetProperty(v => v.ExpiresAtUtc, DateTimeOffset.UtcNow.AddSeconds(-1)));
        }

        Assert.DoesNotContain(await MineAsync(customer, design.TailorId), v => ids.Contains(v.VoucherId));
        foreach (var code in new[] { ours.Code, theirs.Code })
            await AssertRefusedAsync(customer, await RequestAsync(customer, design, code), VoucherMessages.Ended);
        Assert.Equal("Ended", Assert.Single((await TailorListAsync(tailor)).Items).State);
    }

    [Theory]
    [InlineData(1, null)]
    [InlineData(100, 1)]
    public async Task Orders_placed_at_once_cannot_go_past_a_limit(int maxUsesPerCustomer, int? maxUses)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(api, Price);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var voucher = await IssueAsync(admin, TenPercent(NewCode(), maxUses) with { MaxUsesPerCustomer = maxUsesPerCustomer });
        var request = await RequestAsync(customer, design, voucher.Code);

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => customer.Http.PostAsJsonAsync("/api/orders", request)));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(1, (await FindAsync(admin, voucher.Code)).Uses);
    }

    private static async Task<PlaceOrderRequest> RequestAsync(TestUserClient customer, DesignResponse design, string code) =>
        new(design.DesignId, await MeasurementVersionAsync(customer), Home, null, null, "SelfPickup", AcceptCancellationTerms: true, VoucherCode: code);

    private static async Task<VoucherResponse> IssueAsync(TestUserClient admin, CreateVoucherRequest request) =>
        await CreatedAsync<VoucherResponse>(await admin.Http.PostAsJsonAsync("/api/admin/pricing/vouchers", request));

    private static async Task<TailorVoucherResponse> TailorIssueAsync(TestUserClient tailor, CreateTailorVoucherRequest request) =>
        await CreatedAsync<TailorVoucherResponse>(await tailor.Http.PostAsJsonAsync("/api/pricing/me/tailor-vouchers", request));

    private static async Task<OrderDetailResponse> PlaceAsync(TestUserClient customer, PlaceOrderRequest request) =>
        await CreatedAsync<OrderDetailResponse>(await customer.Http.PostAsJsonAsync("/api/orders", request));

    private static async Task<T> CreatedAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<OrderChargesResponse> QuoteAsync(TestUserClient customer, PlaceOrderRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/orders/quote", request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderChargesResponse>())!;
    }

    /// <summary>Both the quote and the order say why.</summary>
    private static async Task AssertRefusedAsync(TestUserClient customer, PlaceOrderRequest request, string message)
    {
        foreach (var path in new[] { "/api/orders/quote", "/api/orders" })
        {
            var response = await customer.Http.PostAsJsonAsync(path, request);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal(message, (await response.Content.ReadFromJsonAsync<Dictionary<string, string>>())!["error"]);
        }
    }

    private static async Task<List<MyVoucherResponse>> MineAsync(TestUserClient customer, string? tailorId = null) =>
        (await customer.Http.GetFromJsonAsync<List<MyVoucherResponse>>($"/api/pricing/me/vouchers?tailorId={tailorId}"))!;

    private static async Task<PagedResponse<TailorVoucherResponse>> TailorListAsync(TestUserClient tailor) =>
        (await tailor.Http.GetFromJsonAsync<PagedResponse<TailorVoucherResponse>>("/api/pricing/me/tailor-vouchers"))!;

    private static async Task<VoucherResponse> FindAsync(TestUserClient admin, string code) =>
        Assert.Single((await admin.Http.GetFromJsonAsync<PagedResponse<VoucherResponse>>($"/api/admin/pricing/vouchers?code={code}"))!.Items);

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, DateOnly? completionDate = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, null, completionDate));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{to}: {await response.Content.ReadAsStringAsync()}");
    }

    private Task<HttpResponseMessage> WebhookAsync(byte[] body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add("x-paystack-signature", FakePaystack.Sign(body));
        return api.CreateAnonymousClient().SendAsync(request);
    }
}
