using Microsoft.Extensions.Logging;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>
/// Runs hourly: when an order has sat in one state too long (<see cref="StalledOrders.Rules"/>), reminds whoever it waits
/// for and, if it still doesn't move, tells admins. A tailor who never sets a completion date also makes the order
/// late, so the customer can cancel with a full refund.
/// </summary>
public sealed class StalledOrderSweep(
    IOrderRepository orders, IOrderQueries queries, INotificationPublisher notifications, ILogger<StalledOrderSweep> logger)
{
    private const int BatchSize = 100;

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var sent = 0;
        foreach (var rule in StalledOrders.Rules)
        {
            foreach (var id in await queries.ListQuietAsync(rule.Status, now - rule.After, rule.Level, BatchSize, ct))
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = id });
                try
                {
                    if (await RemindAsync(id, now, ct)) sent++;
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not send a reminder for order {OrderId}; will retry next run.", id);
                }
            }
        }
        return sent;
    }

    private async Task<bool> RemindAsync(string orderId, DateTimeOffset now, CancellationToken ct)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || StalledOrders.Due(order, now) is not { } rule || !order.Remind(rule.Level)) return false;
        order.MarkTimelineOverdue(now);
        if (!await orders.TrySaveChangesAsync(ct)) return false;

        var link = new NotificationLink(order.Id);
        foreach (var notice in StallNotices.For(order, rule.Level))
        {
            if (notice.To == OrderActor.Admin)
                await notifications.NotifyRoleAsync("Admin", notice.Title, notice.Body, link: link, ct: ct);
            else
                await notifications.NotifyUserAsync(
                    notice.To == OrderActor.Tailor ? order.TailorUserId : order.CustomerUserId, notice.To.ToString(), notice.Title, notice.Body, link: link, ct: ct);
        }
        return true;
    }
}

public sealed record StallNotice(OrderActor To, string Title, string Body);

/// <summary>Plain-language reminders for each stalled state: who is told and what they can do.</summary>
public static class StallNotices
{
    public static IReadOnlyList<StallNotice> For(Order order, int level)
    {
        var name = $"\"{order.Title}\"";
        StallNotice Customer(string title, string body) => new(OrderActor.Customer, title, body);
        StallNotice Tailor(string title, string body) => new(OrderActor.Tailor, title, body);
        StallNotice Admin(string body) => new(OrderActor.Admin, "Order not moving", $"Order {order.Id} ({order.Title}): {body}");

        return (order.Status, level) switch
        {
            (OrderStatus.Placed, 1) => [Tailor("New order waiting", $"A customer is waiting for your answer on {name}. Please accept or decline it.")],
            (OrderStatus.Placed, _) =>
            [
                Customer("Your tailor hasn't answered", $"The tailor hasn't accepted {name} yet. You can keep waiting, or cancel for free and choose another tailor."),
                Admin("the tailor hasn't accepted or declined it for 3 days.")
            ],
            (OrderStatus.Accepted, 1) => [Customer("Ready when you are", $"Your tailor accepted {name}. Pay in the app and they can start.")],
            (OrderStatus.Accepted, _) =>
            [
                Customer("Still want this order?", $"{name} hasn't been paid for, so your tailor can't start. Pay in the app, or cancel it for free."),
                Tailor("Order not paid yet", $"The customer hasn't paid for {name}. Don't start work. You can cancel it if you can't keep the slot.")
            ],
            (OrderStatus.Paid, _) when order.RequiresMaterialPickup => [Admin("paid, but no rider trip was started for the fabric. Check the trips.")],
            (OrderStatus.Paid or OrderStatus.MaterialReceived, 1) =>
                [Tailor("Set the completion date", $"You have what you need for {name}. Set the date it will be ready so the customer knows.")],
            (OrderStatus.Paid or OrderStatus.MaterialReceived, _) =>
            [
                Tailor("Completion date is overdue", $"You still haven't set a date for {name}, so the customer can now cancel with a full refund. Set the date to keep the order."),
                Customer("Your tailor hasn't set a date", $"The tailor hasn't said when {name} will be ready. You can keep waiting, or cancel in the app and get a full refund."),
                Admin($"the tailor hasn't set a completion date for {Order.TimelineGrace.TotalDays:0} days. The customer can now cancel.")
            ],
            (OrderStatus.MaterialPickup, 1) => [Customer("Your fabric is still with you", $"A rider hasn't collected the fabric for {name} yet. If the order asks you to choose a time, please choose one.")],
            (OrderStatus.MaterialPickup, _) => [Admin("the fabric hasn't reached the tailor in 3 days. Check the trip and call the customer.")],
            (OrderStatus.ReadyForPickup, 1) when order.IsSelfPickup => [Customer("Your order is waiting for you", $"{name} is ready. Please collect it from your tailor.")],
            (OrderStatus.ReadyForPickup, 1) => [Customer("Your order is waiting", $"{name} is ready but isn't on its way yet. If the order asks you to choose a delivery time, please choose one.")],
            (OrderStatus.ReadyForPickup, _) =>
            [
                Customer("Your order is still waiting", $"{name} has been ready for a week. {(order.IsSelfPickup ? "Please collect it from your tailor." : "Open the order to choose a delivery time.")}"),
                Admin($"ready for a week but not {(order.IsSelfPickup ? "collected" : "delivered")}, so the tailor's last payment is waiting. Call the customer.")
            ],
            (OrderStatus.OutForDelivery, _) => [Admin("out for delivery for more than 12 hours. Call the rider.")],
            (OrderStatus.Rework, 1) when order.IsSelfPickup => [Customer("Take your garment back for the remake", $"Your tailor needs {name} to start the remake. Please take it to them.")],
            (OrderStatus.Rework, 1) => [Customer("Your remake is waiting", $"{name} hasn't gone back to your tailor yet. If the order asks you to choose a time for the rider, please choose one.")],
            (OrderStatus.Rework, _) => [Admin("a remake was asked for a week ago but the garment isn't back with the tailor.")],
            (OrderStatus.Disputed, 1) => [Admin("disputed for 2 days with no decision. Everyone's money is on hold.")],
            (OrderStatus.Disputed, _) => [Admin("disputed for a week with no decision. Everyone's money is on hold.")],
            _ => []
        };
    }
}
