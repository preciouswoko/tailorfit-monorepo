using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>Order state machine over HTTP: who can read and move an order, events and notifications (T14).</summary>
[Collection(IntegrationCollection.Name)]
public class OrderTests(TailorFitApiFactory api)
{
    [Fact]
    public async Task An_order_runs_from_placed_to_completed_and_everyone_on_it_sees_the_same_timeline()
    {
        var (customer, tailor, orderId) = await NewOrderAsync(requiresPickup: false);
        var rider = await api.CreateClientAsync(TestRoles.Rider);

        var accepted = await MoveAsync(tailor, orderId, new("Accepted", null, null));
        Assert.Equal("Accepted", accepted.Status);
        Assert.DoesNotContain("Paid", accepted.NextActions);

        await SystemAsync(orderId, "Paid");
        var date = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        var timeline = await MoveAsync(tailor, orderId, new("TimelineIssued", null, date));
        Assert.Equal(date, timeline.CompletionDate);
        foreach (var to in new[] { "Cutting", "Sewing", "FittingQC" })
            await MoveAsync(tailor, orderId, new(to, null, null));
        var withoutPhoto = await tailor.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("ReadyForPickup", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, withoutPhoto.StatusCode);
        var ready = await TestOrders.MarkReadyAsync(api, tailor, orderId);
        Assert.Equal("Ready", Assert.Single(ready.Photos!).Kind);

        await AddRiderAsync(orderId, rider.UserId);
        await MoveAsync(rider, orderId, new("OutForDelivery", null, null));
        await MoveAsync(rider, orderId, new("Delivered", null, null));
        var done = await MoveAsync(customer, orderId, new("Completed", null, null));

        Assert.Equal("Completed", done.Status);
        Assert.Empty(done.NextActions);
        Assert.Equal(
            ["Placed", "Accepted", "Paid", "TimelineIssued", "Cutting", "Sewing", "FittingQC", "ReadyForPickup", "OutForDelivery", "Delivered", "Completed"],
            done.Events.Select(e => e.ToStatus));
        Assert.Equal("System", done.Events.Single(e => e.ToStatus == "Paid").Actor);

        foreach (var party in new[] { customer, tailor, rider })
        {
            var seen = await party.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline");
            Assert.Equal(done.Events.Count, seen!.Events.Count);
        }
    }

    [Fact]
    public async Task People_not_on_the_order_get_404_for_reading_and_moving_it()
    {
        var (_, _, orderId) = await NewOrderAsync();
        var otherCustomer = await api.CreateClientAsync(TestRoles.Customer);
        var otherTailor = await api.CreateClientAsync(TestRoles.Tailor);
        var unassignedRider = await api.CreateClientAsync(TestRoles.Rider);

        foreach (var outsider in new[] { otherCustomer, otherTailor, unassignedRider })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await outsider.Http.GetAsync($"/api/orders/{orderId}/timeline")).StatusCode);
            var move = await outsider.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Accepted", null, null));
            Assert.Equal(HttpStatusCode.NotFound, move.StatusCode);
        }

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.GetAsync($"/api/orders/{orderId}/timeline")).StatusCode);
    }

    [Fact]
    public async Task Moves_outside_the_table_are_409_and_bad_input_is_400()
    {
        var (customer, tailor, orderId) = await NewOrderAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(customer, orderId, new("Accepted", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await PostAsync(tailor, orderId, new("Cutting", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(tailor, orderId, new("Teleported", null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(customer, orderId, new("Cancelled", null, null))).StatusCode);

        await MoveAsync(tailor, orderId, new("Accepted", null, null));
        var payingThemselves = await PostAsync(customer, orderId, new("Paid", null, null));
        Assert.Equal(HttpStatusCode.Conflict, payingThemselves.StatusCode);

        var timeline = await customer.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline");
        Assert.Equal("Accepted", timeline!.Status);
        Assert.Equal(2, timeline.Events.Count);
    }

    [Fact]
    public async Task Each_change_notifies_the_other_parties_and_a_dispute_reaches_admins()
    {
        var (customer, tailor, orderId) = await NewOrderAsync();
        var admin = await api.CreateClientAsync(TestRoles.Admin);

        await MoveAsync(tailor, orderId, new("Accepted", null, null));
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Order accepted");
        Assert.DoesNotContain(await InboxAsync(tailor), n => n.Title == "Order accepted");

        await SystemAsync(orderId, "Paid");
        var reason = $"Tailor not responding {Guid.NewGuid():N}";
        var disputed = await MoveAsync(customer, orderId, new("Disputed", reason, null));
        Assert.Equal(["Cancelled", "Completed", "Paid", "Rework"], (await TimelineAsync(admin, orderId)).NextActions.OrderBy(a => a));
        Assert.Equal(reason, disputed.Events[^1].Reason);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Order disputed" && n.Body.Contains(reason));
        Assert.Contains(await InboxAsync(admin), n => n.OrderId == orderId && n.Body.Contains(orderId) && n.Body.Contains(reason));

        var resumed = await MoveAsync(admin, orderId, new("Paid", "Tailor answered", null));
        Assert.Equal("Paid", resumed.Status);
    }

    [Fact]
    public async Task Material_orders_wait_for_pickup_before_the_timeline()
    {
        var (_, tailor, orderId) = await NewOrderAsync(requiresPickup: true);
        await MoveAsync(tailor, orderId, new("Accepted", null, null));
        await SystemAsync(orderId, "Paid");

        var tooEarly = await PostAsync(tailor, orderId, new("TimelineIssued", null, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5)));
        Assert.Equal(HttpStatusCode.Conflict, tooEarly.StatusCode);

        await SystemAsync(orderId, "MaterialPickup");
        await MoveAsync(tailor, orderId, new("MaterialReceived", null, null));
        var issued = await MoveAsync(tailor, orderId, new("TimelineIssued", null, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(5)));
        Assert.Equal("TimelineIssued", issued.Status);
    }

    [Fact]
    public async Task Two_racing_moves_from_the_same_state_save_only_one_event()
    {
        var (customer, tailor, orderId) = await NewOrderAsync();

        // Whether they overlap (row version) or run one after the other (table), the second accept is refused.
        var results = await Task.WhenAll(
            PostAsync(tailor, orderId, new("Accepted", null, null)),
            PostAsync(tailor, orderId, new("Accepted", null, null)));

        Assert.Single(results, r => r.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, r => r.StatusCode == HttpStatusCode.Conflict);
        Assert.Equal(2, (await TimelineAsync(customer, orderId)).Events.Count);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> NewOrderAsync(bool requiresPickup = false)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var order = Unit.OrderTransitionTests.Place("Test agbada", 45_000_00, requiresPickup, customer.UserId, tailor.UserId, DateTimeOffset.UtcNow);

        using var scope = api.Services.CreateScope();
        var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
        orders.Add(order);
        Assert.True(await orders.TrySaveChangesAsync());
        return (customer, tailor, order.Id);
    }

    private async Task SystemAsync(string orderId, string to)
    {
        using var scope = api.Services.CreateScope();
        var result = await scope.ServiceProvider.GetRequiredService<IOrderWorkflow>().ApplySystemTransitionAsync(orderId, to);
        Assert.True(result.IsSuccess, result.Error?.Message);
    }

    private async Task AddRiderAsync(string orderId, string riderUserId)
    {
        using var scope = api.Services.CreateScope();
        Assert.True((await scope.ServiceProvider.GetRequiredService<IOrderWorkflow>().AddRiderAsync(orderId, riderUserId)).IsSuccess);
    }

    private static Task<HttpResponseMessage> PostAsync(TestUserClient who, string orderId, OrderTransitionRequest request) =>
        who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", request);

    private static async Task<OrderTimelineResponse> MoveAsync(TestUserClient who, string orderId, OrderTransitionRequest request)
    {
        var response = await PostAsync(who, orderId, request);
        Assert.True(response.IsSuccessStatusCode, $"{who.Role} -> {request.To}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync()}");
        return (await response.Content.ReadFromJsonAsync<OrderTimelineResponse>())!;
    }

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;
}
