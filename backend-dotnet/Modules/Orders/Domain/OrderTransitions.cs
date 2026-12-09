namespace TailorFit.Modules.Orders.Domain;

/// <summary>One allowed move: from a state to a state, by these actors, with any extra rule.</summary>
public sealed record OrderTransitionRule(
    OrderStatus From,
    OrderStatus To,
    IReadOnlySet<OrderActor> Actors,
    bool ReasonRequired = false,
    Func<Order, bool>? Guard = null,
    string? GuardDescription = null);

/// <summary>
/// The only way an order changes state (Ops runbook: state is never hand-edited). Anything not listed here is refused.
/// Paid comes only from a verified payment (System). Logistics states come from dispatch (System) when a rider's
/// handover is verified with its code and photo (T21), or from an admin with a reason. Once paid, only an admin can
/// cancel, because money must be refunded. Disputes pause the order until an admin resolves them.
/// </summary>
public static class OrderTransitions
{
    private static readonly OrderActor[] DisputeParties = [OrderActor.Customer, OrderActor.Tailor, OrderActor.Admin];

    public static readonly IReadOnlyList<OrderTransitionRule> Rules = Build();

    /// <summary>The rule for this move by this actor on this order, or null with the reason it's refused.</summary>
    public static (OrderTransitionRule? Rule, string? Refusal) Find(Order order, OrderStatus to, OrderActor actor)
    {
        var candidates = Rules.Where(r => r.From == order.Status && r.To == to).ToList();
        if (candidates.Count == 0)
            return (null, $"An order can't go from {order.Status} to {to}.");

        var rule = candidates.FirstOrDefault(r => r.Actors.Contains(actor));
        if (rule is null)
            return (null, $"A {actor} can't move an order from {order.Status} to {to}.");
        if (rule.Guard is not null && !rule.Guard(order))
            return (null, rule.GuardDescription ?? $"This order can't go from {order.Status} to {to}.");
        return (rule, null);
    }

    /// <summary>The states this actor may move the order to now, for the apps to show as actions.</summary>
    public static IReadOnlyList<OrderStatus> NextFor(Order order, OrderActor actor) =>
        Rules.Where(r => r.From == order.Status && r.Actors.Contains(actor) && (r.Guard is null || r.Guard(order)))
            .Select(r => r.To)
            .Distinct()
            .ToList();

    private const string HandoverWhy =
        "The rider records this handover with the 4-digit code and a photo, so it can't be changed by hand.";

    private const string SelfPickupWhy = "The customer is collecting this order from the tailor.";

    private const string NoCancelWhy =
        "The tailor already has the fabric, so this order can't be cancelled. Settle a dispute with a refund, rework or completion.";

    private static List<OrderTransitionRule> Build()
    {
        var rules = new List<OrderTransitionRule>();
        void Add(OrderStatus from, OrderStatus to, OrderActor[] actors, bool reason = false, Func<Order, bool>? guard = null, string? why = null) =>
            rules.Add(new OrderTransitionRule(from, to, actors.ToHashSet(), reason, guard, why));

        // Placing and accepting. A tailor declining is a cancel with a reason.
        Add(OrderStatus.Placed, OrderStatus.Accepted, [OrderActor.Tailor]);
        Add(OrderStatus.Placed, OrderStatus.Cancelled, [OrderActor.Customer, OrderActor.Tailor, OrderActor.Admin], reason: true);
        Add(OrderStatus.Accepted, OrderStatus.Paid, [OrderActor.System]);
        Add(OrderStatus.Accepted, OrderStatus.Cancelled, [OrderActor.Customer, OrderActor.Tailor, OrderActor.Admin, OrderActor.System], reason: true);

        // Material: the customer's fabric is collected first when the order needs it.
        Add(OrderStatus.Paid, OrderStatus.MaterialPickup, [OrderActor.System, OrderActor.Admin],
            guard: o => o.RequiresMaterialPickup, why: "This order has no material to collect.");
        Add(OrderStatus.Paid, OrderStatus.TimelineIssued, [OrderActor.Tailor],
            guard: o => !o.RequiresMaterialPickup, why: "The customer's material must be collected first.");
        // With a rider, the fabric arriving is the rider's verified handover to the tailor (code and photo, T21): it
        // pays the tailor's advance and locks cancellation, so nobody marks it by hand. An admin can record it with a
        // reason when the handover can't be done in the app.
        Add(OrderStatus.MaterialPickup, OrderStatus.MaterialReceived, [OrderActor.System]);
        Add(OrderStatus.MaterialPickup, OrderStatus.MaterialReceived, [OrderActor.Tailor],
            guard: o => !o.HasRiderTrips, why: HandoverWhy);
        Add(OrderStatus.MaterialPickup, OrderStatus.MaterialReceived, [OrderActor.Admin], reason: true);
        Add(OrderStatus.MaterialReceived, OrderStatus.TimelineIssued, [OrderActor.Tailor]);

        // Making the garment.
        Add(OrderStatus.TimelineIssued, OrderStatus.Cutting, [OrderActor.Tailor]);
        Add(OrderStatus.Cutting, OrderStatus.Sewing, [OrderActor.Tailor]);
        Add(OrderStatus.Sewing, OrderStatus.FittingQC, [OrderActor.Tailor]);
        Add(OrderStatus.FittingQC, OrderStatus.Sewing, [OrderActor.Tailor], reason: true);
        Add(OrderStatus.FittingQC, OrderStatus.ReadyForPickup, [OrderActor.Tailor]);

        // Delivery: the rider's verified handovers move these (System); an admin can record one with a reason. Orders
        // from before rider trips (no delivery snapshot) are still moved by their rider.
        Add(OrderStatus.ReadyForPickup, OrderStatus.OutForDelivery, [OrderActor.System],
            guard: o => !o.IsSelfPickup, why: SelfPickupWhy);
        Add(OrderStatus.ReadyForPickup, OrderStatus.OutForDelivery, [OrderActor.Rider],
            guard: o => !o.IsSelfPickup && !o.HasRiderTrips, why: HandoverWhy);
        Add(OrderStatus.ReadyForPickup, OrderStatus.OutForDelivery, [OrderActor.Admin], reason: true,
            guard: o => !o.IsSelfPickup, why: SelfPickupWhy);
        // Self-pickup: the tailor hands the garment to the customer, who then confirms receipt as usual.
        Add(OrderStatus.ReadyForPickup, OrderStatus.Delivered, [OrderActor.Tailor],
            guard: o => o.IsSelfPickup, why: "A rider delivers this order.");
        Add(OrderStatus.OutForDelivery, OrderStatus.Delivered, [OrderActor.System]);
        Add(OrderStatus.OutForDelivery, OrderStatus.Delivered, [OrderActor.Rider], guard: o => !o.HasRiderTrips, why: HandoverWhy);
        Add(OrderStatus.OutForDelivery, OrderStatus.Delivered, [OrderActor.Admin], reason: true);
        Add(OrderStatus.Delivered, OrderStatus.Completed, [OrderActor.Customer, OrderActor.System]);

        // Rework: the customer sends it back, the tailor picks the work up again.
        Add(OrderStatus.Delivered, OrderStatus.Rework, [OrderActor.Customer, OrderActor.Admin], reason: true);
        Add(OrderStatus.Rework, OrderStatus.Sewing, [OrderActor.Tailor]);

        // Once money is held: disputes from either side, cancellation only by an admin (who refunds), and only until
        // the tailor has the fabric. After that nobody cancels: the customer accepted this at checkout.
        foreach (var status in Enum.GetValues<OrderStatus>().Where(OrderStatuses.IsFunded))
        {
            Add(status, OrderStatus.Disputed, DisputeParties, reason: true);
            if (OrderStatuses.TailorHasFabric(status)) Add(status, OrderStatus.Cancelled, [OrderActor.Admin], reason: true, guard: _ => false, why: NoCancelWhy);
            else Add(status, OrderStatus.Cancelled, [OrderActor.Admin], reason: true);
        }

        // An admin resolves a dispute: finish it, cancel it (only if the tailor didn't have the fabric yet), send it to
        // rework, or resume where it stopped. Money can be returned with a refund while it is disputed.
        Add(OrderStatus.Disputed, OrderStatus.Completed, [OrderActor.Admin], reason: true);
        Add(OrderStatus.Disputed, OrderStatus.Cancelled, [OrderActor.Admin], reason: true,
            guard: o => o.StatusBeforeDispute is not { } before || !OrderStatuses.TailorHasFabric(before), why: NoCancelWhy);
        Add(OrderStatus.Disputed, OrderStatus.Rework, [OrderActor.Admin], reason: true);
        foreach (var status in Enum.GetValues<OrderStatus>().Where(OrderStatuses.IsFunded).Where(s => s != OrderStatus.Rework))
        {
            var resumeTo = status;
            Add(OrderStatus.Disputed, resumeTo, [OrderActor.Admin], reason: true,
                guard: o => o.StatusBeforeDispute == resumeTo, why: "A dispute can only resume where the order stopped.");
        }

        return rules;
    }
}
