namespace TailorFit.Modules.Orders.Domain;

/// <summary>A reminder due when an order has sat in one state this long. Level 2 goes out after level 1.</summary>
public sealed record StallRule(OrderStatus Status, int Level, TimeSpan After);

/// <summary>
/// When an order that stopped moving gets a reminder: first the person it waits for, later TailorFit's team too. Late
/// garments are not here (<see cref="Order.IsOverdue"/>), and delivered orders complete by themselves.
/// </summary>
public static class StalledOrders
{
    public static readonly IReadOnlyList<StallRule> Rules =
    [
        new(OrderStatus.Placed, 1, TimeSpan.FromHours(24)),
        new(OrderStatus.Placed, 2, TimeSpan.FromHours(72)),
        new(OrderStatus.Accepted, 1, TimeSpan.FromHours(24)),
        new(OrderStatus.Accepted, 2, TimeSpan.FromHours(72)),
        new(OrderStatus.Paid, 1, TimeSpan.FromHours(24)),
        new(OrderStatus.Paid, 2, Order.TimelineGrace),
        new(OrderStatus.MaterialPickup, 1, TimeSpan.FromHours(24)),
        new(OrderStatus.MaterialPickup, 2, TimeSpan.FromHours(72)),
        new(OrderStatus.MaterialReceived, 1, TimeSpan.FromHours(24)),
        new(OrderStatus.MaterialReceived, 2, Order.TimelineGrace),
        new(OrderStatus.ReadyForPickup, 1, TimeSpan.FromHours(48)),
        new(OrderStatus.ReadyForPickup, 2, TimeSpan.FromDays(7)),
        new(OrderStatus.OutForDelivery, 1, TimeSpan.FromHours(12)),
        new(OrderStatus.Rework, 1, TimeSpan.FromHours(48)),
        new(OrderStatus.Rework, 2, TimeSpan.FromDays(7)),
        new(OrderStatus.Disputed, 1, TimeSpan.FromHours(48)),
        new(OrderStatus.Disputed, 2, TimeSpan.FromDays(7))
    ];

    /// <summary>The latest reminder due for this order and not sent yet, or null. An earlier one that was missed is skipped.</summary>
    public static StallRule? Due(Order order, DateTimeOffset now) =>
        Rules.Where(r => r.Status == order.Status && r.Level > order.RemindersSent && order.UpdatedAtUtc + r.After <= now)
            .MaxBy(r => r.Level);
}
