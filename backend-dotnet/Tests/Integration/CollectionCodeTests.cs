using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// Collecting in person: the tailor can record it only with the code the customer reads out, unless the customer turned
/// codes off or an admin records it with a reason.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class CollectionCodeTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task The_tailor_needs_the_code_only_the_customer_can_see()
    {
        var (customer, tailor, orderId, ready) = await ReadyToCollectAsync();
        Assert.Equal(new CollectionResponse(true, null), ready.Collection);
        Assert.Equal(new CollectionResponse(true, null), (await TimelineAsync(tailor, orderId)).Collection);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(new CollectionResponse(true, null), (await TimelineAsync(admin, orderId)).Collection);
        var code = (await TimelineAsync(customer, orderId)).Collection!.Code!;
        Assert.Matches("^[0-9]{4}$", code);

        Assert.Equal(HttpStatusCode.BadRequest, (await CollectAsync(tailor, orderId, null)).StatusCode);
        var wrong = await CollectAsync(tailor, orderId, Other(code));
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("4 tries left", await wrong.Content.ReadAsStringAsync());
        Assert.Equal("ReadyForPickup", (await TimelineAsync(customer, orderId)).Status);

        var collected = await CollectAsync(tailor, orderId, code);
        Assert.Equal(HttpStatusCode.OK, collected.StatusCode);
        var timeline = (await collected.Content.ReadFromJsonAsync<OrderTimelineResponse>())!;
        Assert.Equal(("Delivered", "Tailor", (CollectionResponse?)null), (timeline.Status, timeline.Events[^1].Actor, timeline.Collection));
    }

    [Fact]
    public async Task Five_wrong_codes_replace_the_code_pause_collection_and_tell_the_customer_and_admins()
    {
        var (customer, tailor, orderId, _) = await ReadyToCollectAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var code = (await TimelineAsync(customer, orderId)).Collection!.Code!;

        for (var i = 0; i < 4; i++)
            Assert.Equal(HttpStatusCode.BadRequest, (await CollectAsync(tailor, orderId, Other(code))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await CollectAsync(tailor, orderId, Other(code))).StatusCode);

        var newCode = (await TimelineAsync(customer, orderId)).Collection!.Code!;
        Assert.NotEqual(code, newCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await CollectAsync(tailor, orderId, newCode)).StatusCode);
        var notice = Assert.Single(await InboxAsync(customer), n => n.Title == "New collection code");
        Assert.DoesNotContain(newCode, notice.Body);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Collection code locked" && n.Body.Contains(orderId));
    }

    [Fact]
    public async Task A_customer_who_turned_codes_off_collects_without_one()
    {
        var (customer, tailor, orderId, _) = await ReadyToCollectAsync();
        await customer.Http.PutAsJsonAsync("/api/customers/me/handover-pin", new HandoverPinSettingRequest(false));

        Assert.Equal(new CollectionResponse(false, null), (await TimelineAsync(customer, orderId)).Collection);
        Assert.Equal(new CollectionResponse(false, null), (await TimelineAsync(tailor, orderId)).Collection);
        Assert.Equal(HttpStatusCode.OK, (await CollectAsync(tailor, orderId, null)).StatusCode);
    }

    [Fact]
    public async Task An_admin_can_record_the_collection_with_a_reason_and_strangers_learn_nothing()
    {
        var (customer, _, orderId, _) = await ReadyToCollectAsync();
        var stranger = await api.CreateClientAsync(TestRoles.Tailor);
        Assert.Equal(HttpStatusCode.NotFound, (await CollectAsync(stranger, orderId, "0000")).StatusCode);

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.BadRequest, (await CollectAsync(admin, orderId, null)).StatusCode);
        var moved = await admin.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions",
            new OrderTransitionRequest("Delivered", "Customer's phone was off; confirmed by call", null));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal("Delivered", (await TimelineAsync(customer, orderId)).Status);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId, OrderTimelineResponse Ready)> ReadyToCollectAsync()
    {
        var (tailor, design) = await PublishedDesignAsync(api, 30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var home = new OrderAddressDto("1 Allen Avenue", "Ikeja", "Lagos", "NG", null, "+2348012345678", null);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders", new PlaceOrderRequest(
            design.DesignId, await MeasurementVersionAsync(customer), home, null, null, "SelfPickup", AcceptCancellationTerms: true));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var orderId = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!.OrderId;

        await MoveAsync(tailor, orderId, new("Accepted", null, null));
        using (var scope = api.Services.CreateScope())
            Assert.True((await scope.ServiceProvider.GetRequiredService<IOrderWorkflow>().ApplySystemTransitionAsync(orderId, "Paid")).IsSuccess);
        await MoveAsync(tailor, orderId, new("TimelineIssued", null, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5)));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, new(step, null, null));
        return (customer, tailor, orderId, await MoveAsync(tailor, orderId, new("ReadyForPickup", null, null)));
    }

    private static string Other(string code) => code == "1234" ? "4321" : "1234";

    private static Task<HttpResponseMessage> CollectAsync(TestUserClient who, string orderId, string? code) =>
        who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Delivered", null, null, code));

    private static async Task<OrderTimelineResponse> MoveAsync(TestUserClient who, string orderId, OrderTransitionRequest request)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{request.To}: {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<OrderTimelineResponse>())!;
    }

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;
}
