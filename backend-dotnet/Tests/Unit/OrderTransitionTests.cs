using System.Reflection;
using TailorFit.Modules.Orders.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>
/// The transition table (T14). The expected table below is written out by hand, separately from
/// <see cref="OrderTransitions"/>, so a change to the rules has to change both.
/// </summary>
public class OrderTransitionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 5, 12, 0, 0, TimeSpan.Zero);
    private const OrderActor C = OrderActor.Customer, T = OrderActor.Tailor, R = OrderActor.Rider, A = OrderActor.Admin, S = OrderActor.System;

    private static readonly OrderStatus[] Funded =
    [
        OrderStatus.Paid,
        OrderStatus.MaterialPickup,
        OrderStatus.MaterialReceived,
        OrderStatus.TimelineIssued,
        OrderStatus.Cutting,
        OrderStatus.Sewing,
        OrderStatus.FittingQC,
        OrderStatus.ReadyForPickup,
        OrderStatus.OutForDelivery,
        OrderStatus.Delivered,
        OrderStatus.Rework
    ];

    /// <summary>
    /// Who may make this move, for an order that does or doesn't need material collected, is or isn't carried by
    /// TailorFit riders (whose handovers move it, T21), and was disputed at Sewing.
    /// </summary>
    private static OrderActor[] Expected(OrderStatus from, OrderStatus to, bool pickup, bool riderTrips)
    {
        switch (from, to)
        {
            case (OrderStatus.Placed, OrderStatus.Accepted): return [T];
            case (OrderStatus.Placed, OrderStatus.Cancelled): return [C, T, A];
            case (OrderStatus.Accepted, OrderStatus.Paid): return [S];
            case (OrderStatus.Accepted, OrderStatus.Cancelled): return [C, T, A, S];
            case (OrderStatus.Paid, OrderStatus.MaterialPickup): return pickup ? [S, A] : [];
            case (OrderStatus.Paid, OrderStatus.TimelineIssued): return pickup ? [] : [T];
            case (OrderStatus.MaterialPickup, OrderStatus.MaterialReceived): return riderTrips ? [S, A] : [T, S, A];
            case (OrderStatus.MaterialPickup, OrderStatus.Cancelled): return [S, A]; // System: the customer missed 3 pickups (T29)
            case (OrderStatus.MaterialReceived, OrderStatus.TimelineIssued): return [T];
            case (OrderStatus.TimelineIssued, OrderStatus.Cutting): return [T];
            case (OrderStatus.Cutting, OrderStatus.Sewing): return [T];
            case (OrderStatus.Sewing, OrderStatus.FittingQC): return [T];
            case (OrderStatus.FittingQC, OrderStatus.Sewing): return [T];
            case (OrderStatus.FittingQC, OrderStatus.ReadyForPickup): return [T];
            case (OrderStatus.ReadyForPickup, OrderStatus.OutForDelivery): return riderTrips ? [S, A] : [R, S, A];
            case (OrderStatus.OutForDelivery, OrderStatus.Delivered): return riderTrips ? [S, A] : [R, S, A];
            case (OrderStatus.OutForDelivery, OrderStatus.ReadyForPickup): return [S, A]; // the customer wasn't there (T29)
            case (OrderStatus.Delivered, OrderStatus.Completed): return [C, S];
            case (OrderStatus.Delivered, OrderStatus.Rework): return [C, A];
            case (OrderStatus.Rework, OrderStatus.Sewing): return riderTrips ? [S, A] : [T, S, A]; // with riders, the return handover (T29)
            case (OrderStatus.Disputed, OrderStatus.Completed or OrderStatus.Rework): return [A];
            case (OrderStatus.Disputed, OrderStatus.Cancelled): return []; // disputed at Sewing: the tailor has the fabric
            case (OrderStatus.Disputed, OrderStatus.Sewing): return [A]; // resumes where it stopped
        }
        // System: a lost or damaged item claim (T29). A late order's customer cancel is covered by its own test.
        if (Funded.Contains(from) && to == OrderStatus.Disputed) return [C, T, R, A, S];
        if (Funded.Contains(from) && to == OrderStatus.Cancelled && !OrderStatuses.TailorHasFabric(from)) return [A];
        return [];
    }

    [Fact]
    public void Only_the_listed_moves_are_allowed_and_only_for_the_listed_actors()
    {
        var mismatches = new List<string>();
        foreach (var pickup in new[] { true, false })
            foreach (var riderTrips in new[] { true, false })
                foreach (var from in Enum.GetValues<OrderStatus>())
                    foreach (var to in Enum.GetValues<OrderStatus>())
                        foreach (var actor in Enum.GetValues<OrderActor>())
                        {
                            var order = OrderAt(from, pickup, beforeDispute: OrderStatus.Sewing, riderTrips: riderTrips);
                            var allowed = OrderTransitions.Find(order, to, actor).Rule is not null;
                            if (allowed != Expected(from, to, pickup, riderTrips).Contains(actor))
                                mismatches.Add($"{from}->{to} by {actor} (pickup {pickup}, rider trips {riderTrips}): table says {(allowed ? "allowed" : "refused")}");
                        }

        Assert.Empty(mismatches);
    }

    [Fact]
    public void Completed_and_cancelled_orders_never_move()
    {
        foreach (var from in new[] { OrderStatus.Completed, OrderStatus.Cancelled })
            foreach (var actor in Enum.GetValues<OrderActor>())
                Assert.Empty(OrderTransitions.NextFor(OrderAt(from), actor));
    }

    [Fact]
    public void Nobody_but_the_platform_can_mark_an_order_paid()
    {
        var paidRules = OrderTransitions.Rules.Where(r => r.To == OrderStatus.Paid && r.From != OrderStatus.Disputed);
        Assert.All(paidRules, r => Assert.Equal([S], r.Actors));
    }

    [Fact]
    public void Every_cancel_dispute_and_rework_needs_a_reason()
    {
        var needReason = OrderTransitions.Rules.Where(r =>
            r.To is OrderStatus.Cancelled or OrderStatus.Disputed or OrderStatus.Rework || r.From == OrderStatus.Disputed);
        Assert.All(needReason, r => Assert.True(r.ReasonRequired, $"{r.From}->{r.To}"));
    }

    [Fact]
    public void With_rider_trips_only_a_verified_handover_or_an_admin_with_a_reason_moves_the_goods()
    {
        var waiting = OrderAt(OrderStatus.MaterialPickup, pickup: true, riderTrips: true);
        Assert.Contains("4-digit code", waiting.Apply(OrderStatus.MaterialReceived, T, "tlr", null, Now)!.Message);
        Assert.DoesNotContain(OrderStatus.MaterialReceived, OrderTransitions.NextFor(waiting, T));
        Assert.Equal(OrderRefusalKind.Invalid, waiting.Apply(OrderStatus.MaterialReceived, A, "adm", " ", Now)!.Kind);
        Assert.Null(waiting.Apply(OrderStatus.MaterialReceived, A, "adm", "Rider's phone died at the tailor's", Now));

        var ready = OrderAt(OrderStatus.ReadyForPickup, riderTrips: true);
        ready.AddRider("rdr", Now);
        Assert.Equal(OrderRefusalKind.NotAllowed, ready.Apply(OrderStatus.OutForDelivery, R, "rdr", null, Now)!.Kind);
        Assert.Equal([OrderStatus.Disputed], OrderTransitions.NextFor(ready, R));
        Assert.Null(ready.Apply(OrderStatus.OutForDelivery, S, null, null, Now));
        Assert.Null(ready.Apply(OrderStatus.Delivered, S, null, null, Now));
    }

    [Fact]
    public void A_happy_path_writes_one_event_per_change_in_order()
    {
        var order = Place("Agbada", 50_000_00, pickup: true);

        Assert.Null(order.Apply(OrderStatus.Accepted, T, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.Paid, S, null, null, Now));
        Assert.Null(order.Apply(OrderStatus.MaterialPickup, S, null, null, Now));
        Assert.Null(order.Apply(OrderStatus.MaterialReceived, T, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.TimelineIssued, T, "tlr", null, Now, DateOnly.FromDateTime(Now.UtcDateTime).AddDays(14)));
        Assert.Null(order.Apply(OrderStatus.Cutting, T, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.Sewing, T, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.FittingQC, T, "tlr", null, Now));
        Assert.Null(order.Apply(OrderStatus.ReadyForPickup, T, "tlr", null, Now));
        order.AddRider("rdr", Now);
        Assert.Null(order.Apply(OrderStatus.OutForDelivery, R, "rdr", null, Now));
        Assert.Null(order.Apply(OrderStatus.Delivered, R, "rdr", null, Now));
        Assert.Null(order.Apply(OrderStatus.Completed, C, "cus", null, Now));

        Assert.Equal(OrderStatus.Completed, order.Status);
        Assert.Equal(Enumerable.Range(1, 13), order.Events.Select(e => e.Sequence));
        Assert.Null(order.Events[0].FromStatus);
        Assert.All(order.Events.Skip(1).Zip(order.Events), p => Assert.Equal(p.Second.ToStatus, p.First.FromStatus));
        Assert.Equal(DateOnly.FromDateTime(Now.UtcDateTime).AddDays(14), order.CompletionDate);
    }

    [Fact]
    public void Someone_not_on_the_order_is_refused_and_nothing_changes()
    {
        var order = Place("Kaftan", 20_000_00, pickup: false);

        Assert.Equal(OrderRefusalKind.NotParticipant, order.Apply(OrderStatus.Accepted, T, "other-tailor", null, Now)!.Kind);
        Assert.Equal(OrderRefusalKind.NotParticipant, order.Apply(OrderStatus.OutForDelivery, R, "rdr", null, Now)!.Kind);
        Assert.Equal(OrderStatus.Placed, order.Status);
        Assert.Single(order.Events);
    }

    [Fact]
    public void Missing_or_long_reasons_and_bad_completion_dates_are_refused()
    {
        var order = Place("Kaftan", 20_000_00, pickup: false);
        var today = DateOnly.FromDateTime(Now.UtcDateTime);

        Assert.Equal(OrderRefusalKind.Invalid, order.Apply(OrderStatus.Cancelled, C, "cus", "  ", Now)!.Kind);
        Assert.Equal(OrderRefusalKind.Invalid, order.Apply(OrderStatus.Cancelled, C, "cus", new string('x', 501), Now)!.Kind);

        order.Apply(OrderStatus.Accepted, T, "tlr", null, Now);
        order.Apply(OrderStatus.Paid, S, null, null, Now);
        foreach (var date in new DateOnly?[] { null, today, today.AddDays(366) })
            Assert.Equal(OrderRefusalKind.Invalid, order.Apply(OrderStatus.TimelineIssued, T, "tlr", null, Now, date)!.Kind);
        Assert.Equal(OrderStatus.Paid, order.Status);
        Assert.Null(order.CompletionDate);
    }

    [Fact]
    public void Nobody_can_cancel_once_the_tailor_has_the_fabric()
    {
        var waiting = OrderAt(OrderStatus.MaterialPickup);
        Assert.Contains(OrderStatus.Cancelled, OrderTransitions.NextFor(waiting, A));
        Assert.Null(waiting.Apply(OrderStatus.Disputed, C, "cus", "Rider never came", Now));
        Assert.Contains(OrderStatus.Cancelled, OrderTransitions.NextFor(waiting, A));

        var received = OrderAt(OrderStatus.MaterialReceived);
        var refusal = received.Apply(OrderStatus.Cancelled, A, "adm", "Customer changed their mind", Now);
        Assert.Contains("already has the fabric", refusal!.Message);
        Assert.Null(received.Apply(OrderStatus.Disputed, C, "cus", "Changed my mind", Now));
        Assert.Contains("already has the fabric", received.Apply(OrderStatus.Cancelled, A, "adm", "Dispute upheld", Now)!.Message);
        Assert.Equal(OrderStatus.Disputed, received.Status);
    }

    [Fact]
    public void A_dispute_resumes_only_where_it_stopped()
    {
        var order = OrderAt(OrderStatus.Cutting);
        Assert.Null(order.Apply(OrderStatus.Disputed, C, "cus", "Tailor stopped answering", Now));
        Assert.Equal(OrderStatus.Cutting, order.StatusBeforeDispute);
        Assert.Equal([OrderStatus.Cutting, OrderStatus.Completed, OrderStatus.Rework],
            OrderTransitions.NextFor(order, A).OrderBy(s => s));

        Assert.Equal(OrderRefusalKind.NotAllowed, order.Apply(OrderStatus.Sewing, A, "adm", "Resume", Now)!.Kind);
        Assert.Null(order.Apply(OrderStatus.Cutting, A, "adm", "Tailor answered", Now));
        Assert.Null(order.StatusBeforeDispute);
    }

    [Fact]
    public void Each_role_is_offered_only_its_own_next_steps()
    {
        var order = OrderAt(OrderStatus.Delivered);

        Assert.Equal([OrderStatus.Completed, OrderStatus.Disputed, OrderStatus.Rework], OrderTransitions.NextFor(order, C).OrderBy(s => s));
        Assert.Equal([OrderStatus.Disputed], OrderTransitions.NextFor(order, T));
        Assert.Equal([OrderStatus.Disputed], OrderTransitions.NextFor(order, R));
    }

    /// <summary>An order already at a state, built by setting its private fields (the table, not the path, is under test).</summary>
    private static Order OrderAt(OrderStatus status, bool pickup = false, OrderStatus? beforeDispute = null, bool riderTrips = false)
    {
        var order = Place("Senator", 30_000_00, pickup);
        Set(order, nameof(Order.Status), status);
        if (riderTrips) Set(order, nameof(Order.Delivery), RiderDelivery(pickup));
        if (status == OrderStatus.Disputed) Set(order, nameof(Order.StatusBeforeDispute), beforeDispute);
        return order;
    }

    /// <summary>A placed order between customer "cus" and tailor "tlr".</summary>
    internal static Order Place(string title, long priceMinor, bool pickup, string customer = "cus", string tailor = "tlr", DateTimeOffset? now = null)
    {
        var address = new OrderAddress("1 Allen Avenue", "Ikeja", "Lagos", "NG", null, "+2348012345678", null);
        var pricing = new OrderPricing(2000, 8000, DeliveryFeePerLeg, 1000, 9000, "PRC-1", "PRC-1", "PRC-1", Now, 0, null);
        return Order.Place(
            new OrderPlacement(
                customer, "TLR-1", tailor, "DSN-1", title, priceMinor, "SET-1", "VER-1", address, pickup ? address : null, null, pricing,
                ChargesFor(priceMinor, pickup)),
            now ?? Now);
    }

    public const long DeliveryFeePerLeg = 200_000;
    public const int VatBps = 750;

    /// <summary>Nigeria VAT 7.5% inside the garment price and each delivery leg, no service fee.</summary>
    public static OrderCharges ChargesFor(long priceMinor, bool pickup)
    {
        var legs = pickup ? 2 : 1;
        var delivery = DeliveryFeePerLeg * legs;
        var garmentTax = TailorFit.Modules.Pricing.Domain.CheckoutCalculator.IncludedTax(priceMinor, VatBps);
        var deliveryTax = TailorFit.Modules.Pricing.Domain.CheckoutCalculator.IncludedTax(delivery, VatBps);
        return new OrderCharges(
            priceMinor, garmentTax, legs, delivery, deliveryTax, 0, 0, priceMinor + delivery, garmentTax + deliveryTax, "TAX-TEST", "VAT", "NG", VatBps);
    }

    /// <summary>A rider-delivery snapshot; only the method matters to the transition table.</summary>
    private static OrderDelivery RiderDelivery(bool pickup) => new(
        DeliveryMethod.Delivery, false, 6.6, 3.3, null, null, 12_000, 1_800, 0, 0, 0, 0, 0, pickup, pickup ? 12_000 : 0, 0, 0, 0, 0, 0);

    private static void Set(Order order, string property, object? value) =>
        typeof(Order).GetProperty(property, BindingFlags.Public | BindingFlags.Instance)!.SetValue(order, value);
}
