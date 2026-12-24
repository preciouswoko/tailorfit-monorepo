using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;
using Xunit;
using static TailorFit.Api.Tests.Integration.Infrastructure.TestHandovers;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// The safeguards on top of T29: goods passed between riders with a code, garments marked ready unfinished, fabric the
/// tailor doesn't give back, orders nobody moves, and debts no payout will cover.
/// </summary>
public partial class ExceptionFlowTests
{
    [Fact]
    public async Task Goods_pass_between_riders_with_a_code_and_the_timeline_names_who_delivered()
    {
        var place = NewPlace();
        var (first, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, tailor, orderId) = await PaidOrderAsync(place, withFabric: true);
        await AcceptAsync(first);
        await HandOverAsync(api, first, customer, orderId, "pickup");
        var tripId = (await ActiveTripAsync(first, orderId)).TripId;
        Assert.Empty((await GoodsAsync(first))!);

        var (second, secondId) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.002, place.Lng);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var reassigned = await admin.Http.PostAsJsonAsync($"/api/admin/dispatch/trips/{tripId}/reassign", new ReassignTripRequest(secondId, "Bike broke down"));
        Assert.True(reassigned.StatusCode == HttpStatusCode.OK, await reassigned.Content.ReadAsStringAsync());
        Assert.Equal(first.UserId, (await reassigned.Content.ReadFromJsonAsync<AdminTripResponse>())!.GoodsWithRiderUserId);

        // The first rider reads out the code; the second can't go on without it, and never sees it.
        var toPass = Assert.Single(await GoodsAsync(first));
        Assert.Equal((tripId, orderId, "Test"), (toPass.TripId, toPass.OrderId, toPass.NextRiderName));
        Assert.Empty(await GoodsAsync(second));
        Assert.Equal("Transfer", (await ActiveTripAsync(second, orderId)).NextHandover);
        Assert.DoesNotContain(toPass.Code, await second.Http.GetStringAsync($"/api/riders/me/trips/{tripId}"));
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(second, tripId, "dropoff", await CodeAsync(tailor, orderId, tripId))).StatusCode);
        var wrong = toPass.Code == "1234" ? "4321" : "1234";
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(second, tripId, "transfer", wrong)).StatusCode);
        var passed = await SendAsync(second, tripId, "transfer", toPass.Code);
        Assert.True(passed.StatusCode == HttpStatusCode.OK, await passed.Content.ReadAsStringAsync());
        Assert.Equal("Dropoff", (await passed.Content.ReadFromJsonAsync<RiderTripResponse>())!.NextHandover);

        Assert.Empty(await GoodsAsync(first));
        Assert.Equal(HttpStatusCode.NotFound, (await first.Http.GetAsync($"/api/orders/{orderId}/timeline")).StatusCode);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "A new rider has your order");
        var record = (await admin.Http.GetFromJsonAsync<AdminTripResponse>($"/api/admin/dispatch/trips/{tripId}"))!.Handovers!.Single(h => h.Stage == "Transfer");
        Assert.Equal((first.UserId, second.UserId), (record.FromRiderUserId, record.RiderUserId));

        await HandOverAsync(api, second, tailor, orderId, "dropoff");
        var arrived = (await TimelineAsync(customer, orderId)).Events[^1];
        Assert.Equal(("MaterialReceived", "Rider", "Test"), (arrived.ToStatus, arrived.Actor, arrived.ActorName));
    }

    [Fact]
    public async Task A_garment_marked_ready_unfinished_after_the_date_can_still_be_refunded_in_full_by_an_admin()
    {
        var (customer, tailor, orderId) = await LateOrderAsync();
        foreach (var step in new[] { "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, step);
        var ready = await TestOrders.MarkReadyAsync(api, tailor, orderId);
        Assert.True(ready.Exceptions!.FinishedLate);

        var seen = await TimelineAsync(customer, orderId);
        Assert.DoesNotContain("Cancelled", seen.NextActions);
        Assert.Contains("Disputed", seen.NextActions);
        Assert.NotNull(Assert.Single(seen.Photos!).Url);

        await MoveAsync(customer, orderId, "Disputed", reason: "This isn't finished: it has no sleeves");
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        await MoveAsync(admin, orderId, "Cancelled", reason: "The photo shows it unfinished");
        var money = await MoneyAsync(orderId);
        Assert.Equal(money.TotalMinor, money.Refunds!.Sum(r => r.AmountMinor));
        Assert.True((await OwedAsync(tailor)).OwedMinor > 0);
        Assert.NotNull((await TimelineAsync(tailor, orderId)).Exceptions!.FabricReturn);
    }

    [Fact]
    public async Task Fabric_not_given_back_in_48_hours_pauses_the_tailors_payouts_until_a_rider_collects_it()
    {
        var (customer, tailor, orderId, rider) = await LateOrderWithRiderAsync();
        await MoveAsync(customer, orderId, "Cancelled", reason: "I can't wait any longer");
        var waiting = (await TimelineAsync(tailor, orderId)).Exceptions!.FabricReturn!;
        Assert.Equal((true, (bool?)false), (waiting.PhotoNeeded, waiting.PayoutsPaused));
        Assert.Null((await TimelineAsync(customer, orderId)).Exceptions!.FabricReturn!.PayoutsPaused);

        // A rider can't take it without a photo, so nobody can argue later about the state it left in.
        await AcceptAsync(rider);
        var trip = await ActiveTripAsync(rider, orderId);
        var code = await CodeAsync(tailor, orderId, trip.TripId);
        var noPhoto = await SendAsync(rider, trip.TripId, "pickup", code);
        Assert.Equal(HttpStatusCode.BadRequest, noPhoto.StatusCode);
        Assert.Contains("photograph", await noPhoto.Content.ReadAsStringAsync());

        await SweepFabricAsync(waiting.DueAtUtc.AddHours(-20));
        await SweepFabricAsync(waiting.DueAtUtc.AddHours(-19));
        Assert.Single(await InboxAsync(tailor), n => n.Title == "Give back the customer's fabric");
        await SweepFabricAsync(waiting.DueAtUtc.AddMinutes(1));
        Assert.True((await TimelineAsync(tailor, orderId)).Exceptions!.FabricReturn!.PayoutsPaused);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Payouts paused");
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Fabric not returned" && n.Body.Contains(orderId));
        Assert.Contains("fabric", await PayoutBlockAsync(tailor, orderId));

        await TestOrders.AddFabricPhotoAsync(api, tailor, orderId);
        Assert.True((await TimelineAsync(tailor, orderId)).Exceptions!.FabricReturn!.PayoutsPaused);
        Assert.Equal("FabricReturn", Assert.Single((await TimelineAsync(customer, orderId)).Photos!).Kind);
        await HandOverAsync(api, rider, tailor, orderId, "pickup");
        var collected = (await TimelineAsync(tailor, orderId)).Exceptions!.FabricReturn!;
        Assert.NotNull(collected.CollectedAtUtc);
        Assert.False(collected.PayoutsPaused);
        Assert.DoesNotContain("fabric", await PayoutBlockAsync(tailor, orderId) ?? string.Empty);
        await HandOverAsync(api, rider, customer, orderId, "dropoff");
    }

    [Fact]
    public async Task An_admin_can_pause_payouts_or_close_a_fabric_return_with_a_reason()
    {
        var (customer, tailor, orderId) = await LateOrderAsync();
        await MoveAsync(customer, orderId, "Cancelled", reason: "I can't wait any longer");
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Task<HttpResponseMessage> ChangeAsync(string action, string? reason) =>
            admin.Http.PostAsJsonAsync($"/api/admin/orders/{orderId}/fabric-return", new ChangeFabricReturnRequest(action, reason));

        Assert.Equal(HttpStatusCode.BadRequest, (await ChangeAsync("Close", " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ChangeAsync("Burn", "x")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync("PausePayouts", "Refuses to hand it over")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ChangeAsync("PausePayouts", "Again")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ChangeAsync("Close", "Customer collected it in person")).StatusCode);
        var closed = (await TimelineAsync(tailor, orderId)).Exceptions!.FabricReturn!;
        Assert.NotNull(closed.ClosedAtUtc);
        Assert.False(closed.PayoutsPaused);
        Assert.Equal(HttpStatusCode.Conflict, (await tailor.Http.PostAsJsonAsync(
            $"/api/orders/{orderId}/photos", new OrderPhotoUploadRequest("FabricReturn", "image/jpeg"))).StatusCode);
    }

    [Fact]
    public async Task A_tailor_who_never_sets_a_date_is_reminded_then_the_customer_can_cancel_with_a_full_refund()
    {
        var (customer, tailor, orderId, _) = await FabricArrivedAsync();
        var now = DateTimeOffset.UtcNow;
        await SweepStalledAsync(now.AddHours(25));
        await SweepStalledAsync(now.AddHours(26));
        Assert.Single(await InboxAsync(tailor), n => n.Title == "Set the completion date");
        Assert.DoesNotContain("Cancelled", (await TimelineAsync(customer, orderId)).NextActions);

        await SweepStalledAsync(now.AddHours(73));
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Your tailor hasn't set a date");
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Order not moving" && n.Body.Contains(orderId));
        Assert.NotNull((await TimelineAsync(customer, orderId)).Exceptions!.LateSinceUtc);
        await MoveAsync(customer, orderId, "Cancelled", reason: "The tailor never gave me a date");
        var money = await MoneyAsync(orderId);
        Assert.Equal(money.TotalMinor, money.Refunds!.Sum(r => r.AmountMinor));
    }

    [Fact]
    public async Task Admins_hear_once_when_a_rider_does_not_collect()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (_, _, orderId) = await PaidOrderAsync(place, withFabric: true);
        await AcceptAsync(rider);
        for (var i = 0; i < 2; i++)
        {
            using var scope = api.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<DispatchSweep>().RunAsync(DateTimeOffset.UtcNow.AddHours(2).AddMinutes(i + 1));
        }
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Single(await InboxAsync(admin), n => n.Body.Contains(orderId) && n.Title == "Rider not moving");
    }

    [Fact]
    public async Task A_tailor_who_owes_and_earns_nothing_is_asked_to_pay_and_the_transfer_is_recorded_once()
    {
        var (customer, tailor, orderId) = await LateOrderAsync();
        await MoveAsync(customer, orderId, "Cancelled", reason: "I can't wait any longer");
        var owed = (await OwedAsync(tailor)).OwedMinor;
        Assert.True(owed > 1_000_00);

        await SweepDebtsAsync(DateTimeOffset.UtcNow.AddDays(13));
        Assert.DoesNotContain(await InboxAsync(tailor), n => n.Title == "You owe TailorFit");
        await SweepDebtsAsync(DateTimeOffset.UtcNow.AddDays(15));
        await SweepDebtsAsync(DateTimeOffset.UtcNow.AddDays(16));
        Assert.Single(await InboxAsync(tailor), n => n.Title == "You owe TailorFit");

        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var listed = (await admin.Http.GetFromJsonAsync<List<TailorDebtorResponse>>("/api/admin/tailor-debts"))!.Single(d => d.TailorUserId == tailor.UserId);
        Assert.Equal(("Test Tailor", owed), (listed.FullName, listed.OwedMinor));
        Assert.NotNull(listed.LastRemindedAtUtc);

        Task<HttpResponseMessage> PaidAsync(long? amount, string? reference) =>
            admin.Http.PostAsJsonAsync($"/api/admin/tailor-debts/{tailor.UserId}/payments", new RecordTailorDebtPaymentRequest(amount, reference));
        var transfer = $"TRF-{Guid.NewGuid():N}"[..20];
        Assert.Equal(HttpStatusCode.BadRequest, (await PaidAsync(1_000_00, " ")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PaidAsync(owed + 1, transfer)).StatusCode);
        var part = await PaidAsync(1_000_00, transfer);
        Assert.True(part.StatusCode == HttpStatusCode.OK, await part.Content.ReadAsStringAsync());
        Assert.Equal(owed - 1_000_00, (await part.Content.ReadFromJsonAsync<TailorDebtResponse>())!.OwedMinor);
        Assert.Equal(HttpStatusCode.Conflict, (await PaidAsync(1_000_00, transfer)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PaidAsync(owed - 1_000_00, transfer + "-2")).StatusCode);
        Assert.Equal(0, (await OwedAsync(tailor)).OwedMinor);
        Assert.DoesNotContain((await admin.Http.GetFromJsonAsync<List<TailorDebtorResponse>>("/api/admin/tailor-debts"))!, d => d.TailorUserId == tailor.UserId);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.Detail.Contains(tailor.UserId));
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId)> LateOrderAsync()
    {
        var (customer, tailor, orderId, _) = await LateOrderWithRiderAsync();
        return (customer, tailor, orderId);
    }

    /// <summary>The customer's fabric is with the tailor, cutting has started and the agreed date has passed.</summary>
    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId, TestUserClient Rider)> LateOrderWithRiderAsync()
    {
        var (customer, tailor, orderId, rider) = await FabricArrivedAsync();
        await MoveAsync(tailor, orderId, "TimelineIssued", Today.AddDays(2));
        await MoveAsync(tailor, orderId, "Cutting");
        await SweepLateAsync(new DateTimeOffset(Today.AddDays(5).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero));
        Assert.NotNull((await TimelineAsync(customer, orderId)).Exceptions!.LateSinceUtc);
        return (customer, tailor, orderId, rider);
    }

    private async Task<(TestUserClient Customer, TestUserClient Tailor, string OrderId, TestUserClient Rider)> FabricArrivedAsync()
    {
        var place = NewPlace();
        var (rider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.001, place.Lng);
        var (customer, tailor, orderId) = await PaidOrderAsync(place, withFabric: true);
        await AcceptAsync(rider);
        await HandOverAsync(api, rider, customer, orderId, "pickup");
        await HandOverAsync(api, rider, tailor, orderId, "dropoff");
        return (customer, tailor, orderId, rider);
    }

    private static async Task<List<GoodsToPassOnResponse>> GoodsAsync(TestUserClient rider) =>
        (await rider.Http.GetFromJsonAsync<List<GoodsToPassOnResponse>>("/api/riders/me/goods-to-pass-on"))!;

    /// <summary>Tries the due payouts, then returns why this order's advance to the tailor is still waiting.</summary>
    private async Task<string?> PayoutBlockAsync(TestUserClient tailor, string orderId)
    {
        using (var scope = api.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<PayoutSweep>().RunAsync(DateTimeOffset.UtcNow);
        return (await MoneyAsync(orderId)).Payouts!.Single(p => p.UserId == tailor.UserId).BlockedReason;
    }

    private async Task SweepFabricAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<FabricReturnSweep>().RunAsync(now);
    }

    private async Task SweepStalledAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<StalledOrderSweep>().RunAsync(now);
    }

    private async Task SweepDebtsAsync(DateTimeOffset now)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<TailorDebtReminderSweep>().RunAsync(now);
    }
}
