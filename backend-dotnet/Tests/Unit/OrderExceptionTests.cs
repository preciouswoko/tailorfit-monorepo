using System.Reflection;
using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>T29: one deadline extension the customer must accept, late orders the customer may cancel, and fit remakes.</summary>
public class OrderExceptionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = DateOnly.FromDateTime(Now.UtcDateTime);

    private static Order Making(DateOnly due)
    {
        var order = OrderTransitionTests.Place("Agbada", 50_000_00, pickup: false);
        Assert.Null(order.Apply(OrderStatus.Accepted, OrderActor.Tailor, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.Paid, OrderActor.System, null, null, Now));
        Assert.Null(order.Apply(OrderStatus.TimelineIssued, OrderActor.Tailor, "tlr", null, Now, Today.AddDays(1)));
        Assert.Null(order.Apply(OrderStatus.Cutting, OrderActor.Tailor, "tlr", null, Now));
        typeof(Order).GetProperty(nameof(Order.CompletionDate), BindingFlags.Public | BindingFlags.Instance)!.SetValue(order, due);
        return order;
    }

    [Fact]
    public void The_tailor_asks_once_and_the_date_moves_only_when_the_customer_accepts()
    {
        var order = Making(Today.AddDays(3));

        Assert.Equal(OrderRefusalKind.Invalid, order.RequestExtension("tlr", Today.AddDays(5), " ", Now)!.Kind);
        Assert.Equal(OrderRefusalKind.Invalid, order.RequestExtension("tlr", Today.AddDays(2), "Power cut", Now)!.Kind);
        Assert.Equal(OrderRefusalKind.NotParticipant, order.RequestExtension("other", Today.AddDays(5), "Power cut", Now)!.Kind);

        Assert.Null(order.RequestExtension("tlr", Today.AddDays(6), "Power cut all week", Now));
        Assert.Equal(Today.AddDays(3), order.CompletionDate);
        Assert.Equal(ExtensionStatus.Pending, order.Extension!.Status);

        Assert.Equal(OrderRefusalKind.NotParticipant, order.AnswerExtension("tlr", true, Now)!.Kind);
        Assert.Null(order.AnswerExtension("cus", true, Now));
        Assert.Equal(Today.AddDays(6), order.CompletionDate);
        Assert.Equal(Today.AddDays(1), order.OriginalCompletionDate);
        Assert.Equal(Today.AddDays(3), order.Extension!.PreviousDate);

        var again = order.RequestExtension("tlr", Today.AddDays(9), "Still behind", Now);
        Assert.Contains("Only one extension", again!.Message);
        Assert.Equal(OrderRefusalKind.NotAllowed, order.AnswerExtension("cus", false, Now)!.Kind);
    }

    [Fact]
    public void A_rejected_request_keeps_the_original_date_and_none_can_be_made_after_the_date()
    {
        var order = Making(Today.AddDays(2));
        Assert.Null(order.RequestExtension("tlr", Today.AddDays(4), "Fabric shrank", Now));
        Assert.Null(order.AnswerExtension("cus", false, Now));
        Assert.Equal(Today.AddDays(2), order.CompletionDate);
        Assert.Equal(ExtensionStatus.Rejected, order.Extension!.Status);

        var late = Making(Today.AddDays(-1));
        Assert.Contains("has passed", late.RequestExtension("tlr", Today.AddDays(4), "Sorry", Now)!.Message);
    }

    [Fact]
    public void An_order_is_late_only_after_the_date_and_a_days_grace_and_never_while_a_request_waits()
    {
        var order = Making(Today);
        var dayAfter = new DateTimeOffset(Today.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        Assert.False(order.MarkLate(dayAfter + TimeSpan.FromHours(23)));
        Assert.Contains(OrderStatus.Disputed, OrderTransitions.NextFor(order, OrderActor.Customer));
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));

        Assert.True(order.MarkLate(dayAfter + Order.LateGrace));
        Assert.False(order.MarkLate(dayAfter + Order.LateGrace + TimeSpan.FromHours(1)));
        Assert.Contains(OrderStatus.Cancelled, OrderTransitions.NextFor(order, OrderActor.Customer));

        var waiting = Making(Today);
        Assert.Null(waiting.RequestExtension("tlr", Today.AddDays(3), "Machine broke", Now));
        Assert.False(waiting.IsOverdue(dayAfter + Order.LateGrace));
    }

    [Fact]
    public void The_customer_cancelling_a_late_order_is_a_full_refund_case()
    {
        var order = Making(Today.AddDays(-3));
        Assert.True(order.MarkLate(Now));
        Assert.Equal(OrderRefusalKind.Invalid, order.Apply(OrderStatus.Cancelled, OrderActor.Customer, "cus", null, Now)!.Kind);
        Assert.Null(order.Apply(OrderStatus.Cancelled, OrderActor.Customer, "cus", "Needed it for a wedding", Now));
        Assert.True(order.CancelledForLateTailor);

        var onTime = Making(Today.AddDays(3));
        Assert.Contains("missed the agreed completion date", onTime.Apply(OrderStatus.Cancelled, OrderActor.Customer, "cus", "Changed my mind", Now)!.Message);
    }

    [Fact]
    public void Remakes_are_limited_to_two_within_three_days_of_delivery()
    {
        var order = Making(Today.AddDays(3));
        foreach (var to in new[] { OrderStatus.Sewing, OrderStatus.FittingQC, OrderStatus.ReadyForPickup })
            Assert.Null(order.Apply(to, OrderActor.Tailor, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.OutForDelivery, OrderActor.Rider, null, null, Now));
        // Riders aren't participants yet; deliver as the platform.
        Assert.Null(order.Apply(OrderStatus.Delivered, OrderActor.System, null, null, Now));
        Assert.Equal(Now, order.DeliveredAtUtc);

        var tooLate = Now + Order.RemakeWindow + TimeSpan.FromMinutes(1);
        Assert.Contains("within 3 days", order.Apply(OrderStatus.Rework, OrderActor.Customer, "cus", "Too tight", tooLate)!.Message);

        for (var i = 0; i < Order.MaxRemakes; i++)
        {
            Assert.Null(order.Apply(OrderStatus.Rework, OrderActor.Customer, "cus", "Too tight", Now));
            Assert.Null(order.Apply(OrderStatus.Sewing, OrderActor.Tailor, "tlr", null, Now));
            Assert.Null(order.Apply(OrderStatus.FittingQC, OrderActor.Tailor, "tlr", null, Now));
            Assert.Null(order.Apply(OrderStatus.ReadyForPickup, OrderActor.Tailor, "tlr", null, Now));
            Assert.Null(order.Apply(OrderStatus.OutForDelivery, OrderActor.System, null, null, Now));
            Assert.Null(order.Apply(OrderStatus.Delivered, OrderActor.System, null, null, Now));
        }

        Assert.Equal(2, order.RemakeCount);
        Assert.Contains("2 remakes already", order.Apply(OrderStatus.Rework, OrderActor.Customer, "cus", "Still tight", Now)!.Message);
        Assert.Null(order.Apply(OrderStatus.Rework, OrderActor.Admin, "adm", "Support agreed a third fix", Now));
    }

    [Fact]
    public void An_unanswered_request_lapses_when_the_garment_is_finished()
    {
        var order = Making(Today.AddDays(3));
        Assert.Null(order.RequestExtension("tlr", Today.AddDays(5), "Busy week", Now));
        foreach (var to in new[] { OrderStatus.Sewing, OrderStatus.FittingQC, OrderStatus.ReadyForPickup })
            Assert.Null(order.Apply(to, OrderActor.Tailor, "tlr", null, Now));
        Assert.Equal(ExtensionStatus.Lapsed, order.Extension!.Status);
        Assert.Equal(Today.AddDays(3), order.CompletionDate);
    }

    [Fact]
    public void A_remake_after_the_original_completion_date_is_never_marked_late_or_cancellable_for_late_tailor()
    {
        // Case 1: on-time tailor finishes, customer asks for a remake after CompletionDate has passed.
        var onTime = Making(Today.AddDays(1));
        foreach (var to in new[] { OrderStatus.Sewing, OrderStatus.FittingQC, OrderStatus.ReadyForPickup })
            Assert.Null(onTime.Apply(to, OrderActor.Tailor, "tlr", null, Now));
        Assert.Null(onTime.Apply(OrderStatus.OutForDelivery, OrderActor.System, null, null, Now));
        Assert.Null(onTime.Apply(OrderStatus.Delivered, OrderActor.System, null, null, Now));

        var afterDue = Now.AddDays(2);
        Assert.Null(onTime.Apply(OrderStatus.Rework, OrderActor.Customer, "cus", "Take in the waist", afterDue));
        Assert.Null(onTime.Apply(OrderStatus.Sewing, OrderActor.Tailor, "tlr", null, afterDue));
        Assert.False(onTime.IsOverdue(afterDue.AddDays(3)));
        Assert.False(onTime.MarkLate(afterDue.AddDays(3)));
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderTransitions.NextFor(onTime, OrderActor.Customer));

        // Case 2: previously late order where customer waited and later asks for a remake.
        var waited = Making(Today.AddDays(-3));
        Assert.True(waited.MarkLate(Now));
        Assert.NotNull(waited.LateSinceUtc);
        foreach (var to in new[] { OrderStatus.Sewing, OrderStatus.FittingQC, OrderStatus.ReadyForPickup })
            Assert.Null(waited.Apply(to, OrderActor.Tailor, "tlr", null, Now));
        Assert.Null(waited.LateSinceUtc);
        Assert.Null(waited.Apply(OrderStatus.OutForDelivery, OrderActor.System, null, null, Now));
        Assert.Null(waited.Apply(OrderStatus.Delivered, OrderActor.System, null, null, Now));
        Assert.Null(waited.Apply(OrderStatus.Rework, OrderActor.Customer, "cus", "Adjust hem", Now.AddDays(1)));
        Assert.Null(waited.Apply(OrderStatus.Sewing, OrderActor.Tailor, "tlr", null, Now.AddDays(1)));
        Assert.False(waited.MarkLate(Now.AddDays(5)));
        Assert.DoesNotContain(OrderStatus.Cancelled, OrderTransitions.NextFor(waited, OrderActor.Customer));
    }
}
