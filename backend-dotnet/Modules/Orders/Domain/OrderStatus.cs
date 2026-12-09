namespace TailorFit.Modules.Orders.Domain;

/// <summary>Every state an order can be in. The happy path runs top to bottom; the last three are exceptions.</summary>
public enum OrderStatus
{
    Placed,
    Accepted,
    Paid,
    MaterialPickup,
    MaterialReceived,
    TimelineIssued,
    Cutting,
    Sewing,
    FittingQC,
    ReadyForPickup,
    OutForDelivery,
    Delivered,
    Completed,
    Cancelled,
    Disputed,
    Rework
}

/// <summary>Who moves an order. System is the platform itself (payment webhooks, dispatch, timers); no API caller is System.</summary>
public enum OrderActor
{
    Customer,
    Tailor,
    Rider,
    Admin,
    System
}

public static class OrderStatuses
{
    public static bool IsTerminal(OrderStatus status) => status is OrderStatus.Completed or OrderStatus.Cancelled;

    /// <summary>Paid and every later working state: money is held, so only an admin can cancel, and either side can dispute.</summary>
    public static bool IsFunded(OrderStatus status) => status is
        OrderStatus.Paid or OrderStatus.MaterialPickup or OrderStatus.MaterialReceived or OrderStatus.TimelineIssued
        or OrderStatus.Cutting or OrderStatus.Sewing or OrderStatus.FittingQC or OrderStatus.ReadyForPickup
        or OrderStatus.OutForDelivery or OrderStatus.Delivered or OrderStatus.Rework;

    /// <summary>
    /// The tailor has the customer's fabric (a rider delivered it, or there was none to collect and work has started):
    /// the tailor has been paid their advance, and nobody can cancel the order any more. The customer accepted this at
    /// checkout. Disputes are settled with a refund, rework or completion instead.
    /// </summary>
    public static bool TailorHasFabric(OrderStatus status) => status is
        OrderStatus.MaterialReceived or OrderStatus.TimelineIssued or OrderStatus.Cutting or OrderStatus.Sewing
        or OrderStatus.FittingQC or OrderStatus.ReadyForPickup or OrderStatus.OutForDelivery or OrderStatus.Delivered
        or OrderStatus.Rework;

    /// <summary>The group each role's order lists use (decision 1).</summary>
    public static string GroupOf(OrderStatus status) => status switch
    {
        OrderStatus.Completed => "Completed",
        OrderStatus.Cancelled => "Cancelled",
        _ => "InProgress"
    };
}
