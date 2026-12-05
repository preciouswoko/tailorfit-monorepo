using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

public interface IOrderRepository
{
    /// <summary>The order with its events and riders, tracked for changes.</summary>
    Task<Order?> FindAsync(string orderId, CancellationToken ct = default);

    void Add(Order order);

    /// <summary>Saves, or returns false when another request changed the order first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

internal static class OrderMessages
{
    public const string ChangedConcurrently = "The order was changed by another request. Reload and try again.";
}

/// <summary>Maps API roles to order actors. Nobody calling the API is System.</summary>
public static class OrderActors
{
    public static OrderActor? FromRole(string? role) => role switch
    {
        "Customer" => OrderActor.Customer,
        "Tailor" => OrderActor.Tailor,
        "Rider" => OrderActor.Rider,
        "Admin" => OrderActor.Admin,
        _ => null
    };
}

public static class OrderTimelineMapper
{
    public static OrderTimelineResponse ToResponse(Order order, OrderActor viewer) => new(
        order.Id,
        order.Title,
        order.Status.ToString(),
        order.PriceMinor,
        order.Currency,
        order.RequiresMaterialPickup,
        order.CompletionDate,
        OrderTransitions.NextFor(order, viewer).Select(s => s.ToString()).ToList(),
        order.Events.OrderBy(e => e.Sequence)
            .Select(e => new OrderEventResponse(
                e.Sequence, e.FromStatus?.ToString(), e.ToStatus.ToString(), e.Actor.ToString(), e.Reason, e.OccurredAtUtc))
            .ToList());
}

/// <summary>Read an order's timeline. Anyone who isn't on the order gets 404, so order ids leak nothing.</summary>
public sealed class GetOrderTimeline(IOrderRepository orders)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(string userId, string role, string orderId, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        var order = await orders.FindAsync(orderId, ct);
        if (actor is null || order is null || !order.IsParticipant(userId, actor.Value)) return Error.NotFound();
        return OrderTimelineMapper.ToResponse(order, actor.Value);
    }
}

/// <summary>
/// Applies one transition from the table, saves it with its event, then tells everyone else on the order (in-app and
/// push). Admins hear about disputes.
/// </summary>
public sealed class OrderStateMachine(IOrderRepository orders, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<OrderTimelineResponse>> MoveAsync(
        string orderId, string? toStatus, OrderActor actor, string? actorUserId, string? reason, DateOnly? completionDate,
        CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || (actorUserId is not null && !order.IsParticipant(actorUserId, actor))) return Error.NotFound();

        var to = Enum.GetValues<OrderStatus>()
            .Select(s => (OrderStatus?)s)
            .FirstOrDefault(s => string.Equals(s.ToString(), toStatus?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (to is null) return Error.Validation($"to must be one of {string.Join(", ", Enum.GetNames<OrderStatus>())}.");

        var refusal = order.Apply(to.Value, actor, actorUserId, reason, clock.GetUtcNow(), completionDate);
        if (refusal is not null)
        {
            return refusal.Kind switch
            {
                OrderRefusalKind.NotParticipant => Error.NotFound(),
                OrderRefusalKind.Invalid => Error.Validation(refusal.Message),
                _ => Error.Conflict(refusal.Message)
            };
        }

        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        await NotifyAsync(order, actor, actorUserId, ct);
        return OrderTimelineMapper.ToResponse(order, actor);
    }

    private async Task NotifyAsync(Order order, OrderActor actor, string? actorUserId, CancellationToken ct)
    {
        var latest = order.Events[^1];
        var (title, body) = OrderNotices.For(order, latest);

        var recipients = new List<(string UserId, string Role)> { (order.CustomerUserId, "Customer"), (order.TailorUserId, "Tailor") };
        recipients.AddRange(order.Riders.Select(r => (r.RiderUserId, "Rider")));
        foreach (var (userId, role) in recipients.Distinct().Where(r => r.UserId != actorUserId))
            await notifications.NotifyUserAsync(userId, role, title, body, ct: ct);

        if (order.Status == OrderStatus.Disputed && actor != OrderActor.Admin)
            await notifications.NotifyRoleAsync("Admin", "Order disputed", $"Order {order.Id} ({order.Title}) was disputed: {latest.Reason}", ct: ct);
    }
}

/// <summary>Plain-language notices for each state.</summary>
public static class OrderNotices
{
    public static (string Title, string Body) For(Order order, OrderEvent change)
    {
        var name = $"Your order \"{order.Title}\"";
        var (title, body) = change.ToStatus switch
        {
            OrderStatus.Accepted => ("Order accepted", $"{name} was accepted by the tailor."),
            OrderStatus.Paid => ("Payment received", $"Payment for {name} is held safely until you receive it."),
            OrderStatus.MaterialPickup => ("Material pickup", $"A rider is collecting the material for {name}."),
            OrderStatus.MaterialReceived => ("Material received", $"The tailor received the material for {name}."),
            OrderStatus.TimelineIssued => ("Completion date set", $"{name} will be ready by {order.CompletionDate:d MMM yyyy}."),
            OrderStatus.Cutting => ("Cutting started", $"The tailor started cutting {name}."),
            OrderStatus.Sewing => ("Sewing", $"{name} is being sewn."),
            OrderStatus.FittingQC => ("Fitting and quality check", $"{name} is in fitting and quality check."),
            OrderStatus.ReadyForPickup => ("Ready", $"{name} is ready for delivery."),
            OrderStatus.OutForDelivery => ("Out for delivery", $"{name} is on its way."),
            OrderStatus.Delivered => ("Delivered", $"{name} was delivered. Confirm you received it, or ask for changes."),
            OrderStatus.Completed => ("Order completed", $"{name} is complete."),
            OrderStatus.Cancelled when change is { FromStatus: OrderStatus.Placed, Actor: OrderActor.Tailor } =>
                ("Order declined", $"The tailor declined {name}."),
            OrderStatus.Cancelled => ("Order cancelled", $"{name} was cancelled."),
            OrderStatus.Disputed => ("Order disputed", $"{name} is on hold while TailorFit looks into it."),
            OrderStatus.Rework => ("Changes requested", $"{name} is going back to the tailor for changes."),
            _ => ("Order updated", $"{name} is now {change.ToStatus}.")
        };
        return change.Reason is null ? (title, body) : (title, $"{body} Reason: {change.Reason}");
    }
}

/// <summary>A signed-in customer, tailor, rider or admin moves an order.</summary>
public sealed class TransitionOrder(OrderStateMachine machine)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(
        string userId, string role, string orderId, OrderTransitionRequest request, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        if (actor is null) return Error.NotFound();
        return await machine.MoveAsync(orderId, request.To, actor.Value, userId, request.Reason, request.CompletionDate, ct);
    }
}

/// <summary>The platform's own moves, for payments, dispatch and timers.</summary>
public sealed class OrderWorkflow(OrderStateMachine machine, IOrderRepository orders, IOrderQueries queries, TimeProvider clock) : IOrderWorkflow
{
    public async Task<OrderPaymentInfo?> FindForPaymentAsync(string orderId, CancellationToken ct = default) =>
        (await queries.FindManyAsync([orderId], ct)).Select(ToPaymentInfo).FirstOrDefault();

    public async Task<IReadOnlyList<OrderPaymentInfo>> FindManyForPaymentAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
        (await queries.FindManyAsync(orderIds, ct)).Select(ToPaymentInfo).ToList();

    private static OrderPaymentInfo ToPaymentInfo(Order o) => new(
        o.Id, o.CustomerUserId, o.TailorUserId, o.Title, o.Status.ToString(), OrderStatuses.IsFunded(o.Status) || o.Status == OrderStatus.Disputed,
        o.PriceMinor, o.Currency, o.Charges?.TotalMinor ?? 0, o.Charges?.TaxMinor ?? 0,
        o.Charges is { TaxName: not null, TaxMinor: > 0 } c ? $"{c.TaxName}:{c.TaxCountryCode}" : null);

    public Task<Result<OrderTimelineResponse>> ApplySystemTransitionAsync(
        string orderId, string toStatus, string? reason = null, CancellationToken ct = default) =>
        machine.MoveAsync(orderId, toStatus, OrderActor.System, null, reason, null, ct);

    public async Task<Result<bool>> AddRiderAsync(string orderId, string riderUserId, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        order.AddRider(riderUserId, clock.GetUtcNow());
        return await orders.TrySaveChangesAsync(ct) ? true : Error.Conflict(OrderMessages.ChangedConcurrently);
    }
}
