using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>What keeps an order moving: overdue timelines, garments finished late, remake dates, fabric going home, reminders.</summary>
public class OrderSafeguardTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);
    private static readonly OrderStatus[] ToReady = [OrderStatus.Cutting, OrderStatus.Sewing, OrderStatus.FittingQC, OrderStatus.ReadyForPickup];

    private static Order Paid(bool pickup = false)
    {
        var order = OrderTransitionTests.Place("Agbada", 50_000_00, pickup);
        Tailor(order, OrderStatus.Accepted, Now);
        Platform(order, OrderStatus.Paid, Now);
        return order;
    }

    private static Order Making(DateTimeOffset at, bool pickup = false)
    {
        var order = Paid(pickup);
        if (pickup)
        {
            Platform(order, OrderStatus.MaterialPickup, Now);
            Platform(order, OrderStatus.MaterialReceived, Now);
        }
        Assert.Null(order.Apply(OrderStatus.TimelineIssued, OrderActor.Tailor, "tlr", null, at, Today.AddDays(2)));
        return order;
    }

    private static void Tailor(Order order, OrderStatus to, DateTimeOffset at) => Assert.Null(order.Apply(to, OrderActor.Tailor, "tlr", null, at));

    private static void Platform(Order order, OrderStatus to, DateTimeOffset at) => Assert.Null(order.Apply(to, OrderActor.System, null, null, at));

    [Fact]
    public void A_tailor_who_never_sets_a_date_lets_the_customer_cancel_in_full_and_setting_it_ends_that()
    {
        var order = Paid();
        Assert.False(order.MarkTimelineOverdue(Now + Order.TimelineGrace - TimeSpan.FromMinutes(1)));
        Assert.True(order.MarkTimelineOverdue(Now + Order.TimelineGrace));
        Assert.False(order.MarkTimelineOverdue(Now + Order.TimelineGrace));
        Assert.Contains(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));

        var saved = Now + Order.TimelineGrace + TimeSpan.FromHours(1);
        Assert.Null(order.Apply(OrderStatus.TimelineIssued, OrderActor.Tailor, "tlr", null, saved, Today.AddDays(9)));
        Assert.Null(order.LateSinceUtc);
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));
    }

    [Fact]
    public void An_order_waiting_for_the_riders_fabric_run_is_not_the_tailors_delay()
    {
        var order = Paid(pickup: true);
        Assert.False(order.MarkTimelineOverdue(Now.AddDays(30)));
    }

    [Fact]
    public void Saying_ready_after_being_late_only_lets_an_admin_cancel_once_the_customer_disputes_it()
    {
        var late = Now.AddDays(10);
        var order = Making(Now);
        Assert.True(order.MarkLate(late));
        foreach (var to in ToReady) Tailor(order, to, late);

        Assert.True(order.FinishedLate);
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));
        Assert.Null(order.Apply(OrderStatus.Disputed, OrderActor.Customer, "cus", "The photo shows no sleeves", late));
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));

        Assert.Null(order.Apply(OrderStatus.Cancelled, OrderActor.Admin, "adm", "Not finished", late));
        Assert.True(order.CancelledForLateTailor);
    }

    [Fact]
    public void An_admin_can_send_an_unfinished_garment_back_to_sewing()
    {
        var order = Making(Now);
        foreach (var to in ToReady) Tailor(order, to, Now);
        Assert.False(order.FinishedLate);
        Assert.Null(order.Apply(OrderStatus.Disputed, OrderActor.Customer, "cus", "Buttons missing", Now));
        Assert.Null(order.Apply(OrderStatus.Sewing, OrderActor.Admin, "adm", "Finish the buttons", Now));
        Assert.Equal(OrderStatus.Sewing, order.Status);
    }

    [Fact]
    public void A_remake_is_due_a_week_after_the_garment_is_back_then_late_like_any_order()
    {
        var order = Making(Now);
        foreach (var to in ToReady) Tailor(order, to, Now);
        Platform(order, OrderStatus.OutForDelivery, Now);
        Platform(order, OrderStatus.Delivered, Now);
        Assert.Null(order.Apply(OrderStatus.Rework, OrderActor.Customer, "cus", "Too tight", Now));
        Assert.Null(order.RemakeDueDate);
        Assert.False(order.IsOverdue(Now.AddDays(60)));

        var back = Now.AddDays(4);
        Tailor(order, OrderStatus.Sewing, back);
        var due = DateOnly.FromDateTime(back.UtcDateTime).AddDays(Order.RemakeDays);
        Assert.Equal(due, order.RemakeDueDate);
        var lateAt = new DateTimeOffset(due.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) + Order.LateGrace;
        Assert.False(order.MarkLate(lateAt.AddMinutes(-1)));
        Assert.True(order.MarkLate(lateAt));
        Assert.Contains(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));
    }

    [Fact]
    public void Fabric_held_too_long_pauses_payouts_until_it_is_collected_or_closed()
    {
        var order = CancelledWithFabric();
        Assert.Equal(Now.AddDays(10) + Order.FabricReturnTime, order.FabricReturn!.DueAtUtc);
        Assert.False(order.FabricReturn.PausesPayouts);

        Assert.True(order.HoldFabricReturn(Now));
        Assert.False(order.HoldFabricReturn(Now));
        Assert.True(order.FabricReturn!.PausesPayouts);
        order.RecordFabricCollected(Now);
        Assert.False(order.FabricReturn!.PausesPayouts);
        Assert.False(order.CloseFabricReturn(Now));

        var settled = CancelledWithFabric();
        Assert.True(settled.HoldFabricReturn(Now));
        Assert.True(settled.CloseFabricReturn(Now));
        Assert.False(settled.FabricReturn!.PausesPayouts);
    }

    private static Order CancelledWithFabric()
    {
        var order = Making(Now, pickup: true);
        typeof(Order).GetProperty(nameof(Order.Delivery))!.SetValue(order, OrderDelivery.SelfPickup(6.5, 3.4) with { Method = DeliveryMethod.Delivery });
        Assert.True(order.MarkLate(Now.AddDays(10)));
        Assert.Null(order.Apply(OrderStatus.Cancelled, OrderActor.Customer, "cus", "Too late now", Now.AddDays(10)));
        return order;
    }

    [Fact]
    public void Photos_belong_to_their_order_and_are_limited()
    {
        var order = Paid();
        Assert.Throws<ArgumentException>(() => order.AddPhoto(OrderPhotoKind.Ready, "orders/ORD-OTHER/ready/p.jpg", Now));
        for (var i = 0; i < Order.MaxPhotos; i++)
            Assert.True(order.AddPhoto(OrderPhotoKind.Ready, $"{order.PhotoFolder(OrderPhotoKind.Ready)}{i}.jpg", Now));
        Assert.False(order.AddPhoto(OrderPhotoKind.Ready, order.PhotoFolder(OrderPhotoKind.Ready) + "more.jpg", Now));
    }

    [Fact]
    public void Each_reminder_goes_out_once_and_moving_the_order_starts_again()
    {
        var order = OrderTransitionTests.Place("Agbada", 50_000_00, pickup: false);
        var placed = order.UpdatedAtUtc;
        Assert.Null(StalledOrders.Due(order, placed.AddHours(23)));
        Assert.Equal(1, StalledOrders.Due(order, placed.AddHours(24))!.Level);
        Assert.True(order.Remind(1));
        Assert.Null(StalledOrders.Due(order, placed.AddHours(71)));
        Assert.Equal(2, StalledOrders.Due(order, placed.AddHours(72))!.Level);
        Assert.True(order.Remind(2));
        Assert.False(order.Remind(1));
        Assert.Null(StalledOrders.Due(order, placed.AddDays(90)));

        Assert.Null(order.Apply(OrderStatus.Accepted, OrderActor.Tailor, "tlr", null, Now));
        Assert.Equal(0, order.RemindersSent);
    }
}
