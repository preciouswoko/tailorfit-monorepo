using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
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

    public const string AcceptCancellationTerms =
        "Tick \"I accept\" to agree that the order can't be cancelled once the tailor has your fabric (acceptCancellationTerms).";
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
    public static OrderTimelineResponse ToResponse(Order order, OrderActor viewer, DateTimeOffset? now = null) => new(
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
            .ToList(),
        Exceptions(order, viewer, now ?? DateTimeOffset.UtcNow));

    private static OrderExceptionsResponse Exceptions(Order order, OrderActor viewer, DateTimeOffset now) => new(
        order.OriginalCompletionDate,
        order.Extension is { } e
            ? new CompletionExtensionResponse(e.PreviousDate, e.RequestedDate, e.Reason, e.RequestedAtUtc, e.Status.ToString(), e.AnsweredAtUtc)
            : null,
        viewer == OrderActor.Tailor && order.Extension is null && Order.IsBeingMade(order.Status)
            && order.CompletionDate is { } date && DateOnly.FromDateTime(now.UtcDateTime) <= date,
        order.LateSinceUtc,
        order.RemakeCount,
        Math.Max(0, Order.MaxRemakes - order.RemakeCount),
        order.Status == OrderStatus.Delivered && order.DeliveredAtUtc is { } delivered ? delivered + Order.RemakeWindow : null,
        order.CancelledForLateTailor);
}

/// <summary>Read an order's timeline. Anyone who isn't on the order gets 404, so order ids leak nothing.</summary>
public sealed class GetOrderTimeline(IOrderRepository orders, CollectionCodes collection, TimeProvider clock)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(string userId, string role, string orderId, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        var order = await orders.FindAsync(orderId, ct);
        if (actor is null || order is null || !order.IsParticipant(userId, actor.Value)) return Error.NotFound();
        return OrderTimelineMapper.ToResponse(order, actor.Value, clock.GetUtcNow()) with
        {
            Collection = await collection.DescribeAsync(order, actor.Value, ct)
        };
    }
}

/// <summary>
/// Applies one transition from the table, saves it with its event, then tells everyone else on the order (in-app and
/// push). Admins hear about disputes.
/// </summary>
public sealed class OrderStateMachine(
    IOrderRepository orders,
    INotificationPublisher notifications,
    IServiceProvider services,
    ILogger<OrderStateMachine> logger,
    TimeProvider clock)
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
        var latest = order.Events[^1];
        await PublishAsync(new OrderStatusChanged(order.Id, latest.FromStatus!.Value.ToString(), latest.ToStatus.ToString(), actor.ToString()), ct);
        return OrderTimelineMapper.ToResponse(order, actor, clock.GetUtcNow());
    }

    // Handlers are resolved when needed, not injected: dispatch's handler itself moves orders through this class.
    private async Task PublishAsync(OrderStatusChanged change, CancellationToken ct)
    {
        foreach (var handler in services.GetServices<IOrderStatusChangedHandler>())
        {
            try
            {
                await handler.HandleAsync(change, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "{Handler} failed for order {OrderId} moving to {Status}; it will be repaired later.",
                    handler.GetType().Name, change.OrderId, change.ToStatus);
            }
        }
    }

    private async Task NotifyAsync(Order order, OrderActor actor, string? actorUserId, CancellationToken ct)
    {
        var latest = order.Events[^1];
        var (title, body) = OrderNotices.For(order, latest);

        var recipients = new List<(string UserId, string Role)> { (order.CustomerUserId, "Customer"), (order.TailorUserId, "Tailor") };
        recipients.AddRange(order.Riders.Select(r => (r.RiderUserId, "Rider")));
        foreach (var (userId, role) in recipients.Distinct().Where(r => r.UserId != actorUserId))
            await notifications.NotifyUserAsync(userId, role, title, body, link: new NotificationLink(order.Id), ct: ct);

        if (order.Status == OrderStatus.Disputed && actor != OrderActor.Admin)
            await notifications.NotifyRoleAsync("Admin", "Order disputed", $"Order {order.Id} ({order.Title}) was disputed: {latest.Reason}",
                link: new NotificationLink(order.Id), ct: ct);
    }
}

/// <summary>Plain-language notices for each state.</summary>
public static class OrderNotices
{
    public static (string Title, string Body) For(Order order, OrderEvent change)
    {
        var name = $"\"{order.Title}\"";
        var (title, body) = change.ToStatus switch
        {
            OrderStatus.Accepted => ("Order accepted", $"Good news! Your tailor accepted {name}. You can pay now to get it started."),
            OrderStatus.Paid => ("Payment received", $"Thank you! We've received the payment for {name} and are holding it safely until you have your garment."),
            OrderStatus.MaterialPickup => ("Material pickup", $"A rider is on the way to collect your fabric for {name}."),
            OrderStatus.MaterialReceived => ("Material received", $"Your fabric for {name} has arrived safely with the tailor."),
            OrderStatus.TimelineIssued => ("Completion date set", $"Your tailor plans to have {name} ready by {order.CompletionDate:d MMM yyyy}."),
            OrderStatus.Cutting => ("Cutting started", $"Work has begun! Your tailor has started cutting {name}."),
            OrderStatus.Sewing => ("Sewing", $"{name} is being sewn now."),
            OrderStatus.FittingQC => ("Fitting and quality check", $"Almost there! {name} is having its fitting and quality check."),
            OrderStatus.ReadyForPickup when change.FromStatus == OrderStatus.OutForDelivery =>
                ("Back at the workshop", $"We couldn't hand over {name}, so it's safe back at the tailor's workshop. Choose a new delivery time in the app."),
            OrderStatus.ReadyForPickup when order.IsSelfPickup =>
                ("Ready to collect", $"{name} is ready! You can collect it from your tailor. " +
                    "If the order shows a collection code, read it out only once you have the garment."),
            OrderStatus.ReadyForPickup => ("Ready", $"{name} is ready, and a rider will bring it to you soon."),
            OrderStatus.OutForDelivery => ("Out for delivery", $"{name} is on its way to you."),
            OrderStatus.Delivered when order.IsSelfPickup =>
                ("Collected", $"You've collected {name}. We hope you love it! Please confirm you're happy, or ask for changes."),
            OrderStatus.Delivered => ("Delivered", $"{name} has been delivered. We hope you love it! Please confirm you're happy, or ask for changes."),
            OrderStatus.Completed => ("Order completed", $"{name} is complete. Thank you for choosing TailorFit!"),
            OrderStatus.Cancelled when change is { FromStatus: OrderStatus.Placed, Actor: OrderActor.Tailor } =>
                ("Order declined", $"Sorry, the tailor can't take on {name} right now. You haven't been charged."),
            OrderStatus.Cancelled when order.CancelledForLateTailor =>
                ("Order cancelled", $"{name} was cancelled because the tailor missed the agreed completion date. The customer gets a full refund."),
            OrderStatus.Cancelled => ("Order cancelled", $"{name} has been cancelled."),
            OrderStatus.Disputed => ("Order disputed", $"{name} is on hold while our team looks into it. We'll keep you posted."),
            OrderStatus.Rework when order.HasRiderTrips =>
                ("Remake requested", $"{name} is going back to the tailor for a fit remake. A rider will collect it from you."),
            OrderStatus.Rework => ("Remake requested", $"{name} is going back to the tailor for a fit remake."),
            _ => ("Order updated", $"{name} is now {change.ToStatus}.")
        };
        return change.Reason is null ? (title, body) : (title, $"{body} Reason: {change.Reason}");
    }
}

/// <summary>
/// A signed-in customer, tailor, rider or admin moves an order. An admin's move is an override (resolving a dispute,
/// recording a handover by hand, cancelling), so it is also written to the audit log (T26). A tailor recording that the
/// customer collected the garment must give the customer's code first, unless the customer turned codes off.
/// </summary>
public sealed class TransitionOrder(OrderStateMachine machine, CollectionCodes collection, IOrderRepository orders, IAuditLog audit)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(
        string userId, string role, string orderId, OrderTransitionRequest request, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        if (actor is null) return Error.NotFound();

        if (actor == OrderActor.Tailor && OrderStatusNames.Parse(request.To) == OrderStatus.Delivered
            && await collection.CheckAsync(orderId, userId, request.CollectionCode, ct) is { } refusal)
            return refusal;

        var result = await machine.MoveAsync(orderId, request.To, actor.Value, userId, request.Reason, request.CompletionDate, ct);

        if (result.IsSuccess && actor == OrderActor.Admin)
        {
            // Pick the admin's own transition event (downstream handlers such as Paid -> MaterialPickup may append System events).
            var adminEvent = result.Value!.Events.LastOrDefault(e => e.Actor == nameof(OrderActor.Admin)) ?? result.Value!.Events[^1];
            await audit.RecordAsync(
                userId, AuditActions.OrderMovedByAdmin, AuditSubjectTypes.Order, orderId,
                $"{adminEvent.FromStatus} -> {adminEvent.ToStatus}: {adminEvent.Reason}", ct);
        }

        if (result.IsSuccess && result.Value!.Status == nameof(OrderStatus.ReadyForPickup) && await orders.FindAsync(orderId, ct) is { } ready)
            return result.Value with { Collection = await collection.DescribeAsync(ready, actor.Value, ct) };
        return result;
    }
}

/// <summary>
/// The customer confirms they have their garment (Delivered to Completed). Completing the order releases its escrow to
/// the tailor (T24); the escrow timer does the same when the customer doesn't answer.
/// </summary>
public sealed class ConfirmReceipt(OrderStateMachine machine)
{
    public Task<Result<OrderTimelineResponse>> HandleAsync(string customerUserId, string orderId, CancellationToken ct = default) =>
        machine.MoveAsync(orderId, nameof(OrderStatus.Completed), OrderActor.Customer, customerUserId, null, null, ct);
}

/// <summary>The customer's orders for given designs, for modules that show a design's order beside it.</summary>
public sealed class CustomerDesignOrders(IOrderQueries queries) : ICustomerDesignOrders
{
    public async Task<IReadOnlyList<CustomerDesignOrder>> ListAsync(
        string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default) =>
        designIds.Count == 0
            ? []
            : (await queries.ListForDesignsAsync(customerUserId, designIds, ct))
                .Select(o => new CustomerDesignOrder(
                    o.Id, o.DesignId!, o.Title, o.Status.ToString(), OrderStatuses.IsFunded(o.Status) || o.Status is OrderStatus.Disputed or OrderStatus.Completed,
                    o.Charges?.TotalMinor ?? 0, o.Currency, o.PlacedAtUtc))
                .ToList();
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
        o.Charges is { TaxName: not null, TaxMinor: > 0 } c ? $"{c.TaxName}:{c.TaxCountryCode}" : null,
        o.Charges is { } m && o.Pricing is { } p
            ? new OrderMoneySplit(
                m.GarmentMinor, m.GarmentTaxMinor, m.DeliveryFeeMinor, m.DeliveryTaxMinor, m.ServiceFeeMinor, m.ServiceFeeTaxMinor,
                m.DeliveryExtrasMinor, p.TailorShareBps, m.DiscountPaidByTailor ? m.DiscountMinor - m.DiscountTaxMinor : 0)
            : null,
        o.CancelledForLateTailor,
        o.UpdatedAtUtc);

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

    public async Task<Result<bool>> RemoveRiderAsync(string orderId, string riderUserId, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        if (!order.RemoveRider(riderUserId)) return true;
        return await orders.TrySaveChangesAsync(ct) ? true : Error.Conflict(OrderMessages.ChangedConcurrently);
    }

    public async Task<OrderDispatchInfo?> FindForDispatchAsync(string orderId, CancellationToken ct = default) =>
        (await queries.FindManyAsync([orderId], ct)).Select(ToDispatchInfo).FirstOrDefault();

    public async Task<OrderStopAddresses?> FindStopAddressesAsync(string orderId, CancellationToken ct = default) =>
        (await queries.FindManyAsync([orderId], ct))
            .Select(o => new OrderStopAddresses(o.Id, o.CustomerUserId, o.TailorUserId, Stop(o.MaterialPickupAddress), Stop(o.DeliveryAddress)))
            .FirstOrDefault();

    private static OrderStopAddress? Stop(OrderAddress? a) =>
        a is null ? null : new OrderStopAddress(a.Line, a.City, a.Region, a.CountryCode, a.PostalCode, a.PhoneNumber, a.Directions);

    public Task<IReadOnlyList<string>> ListAwaitingRidersAsync(int limit, int skip = 0, CancellationToken ct = default) =>
        queries.ListAwaitingRidersAsync(limit, skip, ct);

    public Task<IReadOnlyDictionary<string, int>> CountCompletedOrdersByRiderUserAsync(string customerUserId, CancellationToken ct = default) =>
        queries.CountCompletedOrdersByRiderUserAsync(customerUserId, ct);

    public Task<IReadOnlyList<string>> ListCustomerOrderIdsAsync(string customerUserId, CancellationToken ct = default) =>
        queries.ListCustomerOrderIdsAsync(customerUserId, ct);

    public Task<IReadOnlyList<string>> ListDeliveredBeforeAsync(DateTimeOffset deliveredBefore, int limit, CancellationToken ct = default) =>
        queries.ListInStatusSinceBeforeAsync(OrderStatus.Delivered, deliveredBefore, limit, ct);

    private static OrderDispatchInfo ToDispatchInfo(Order o)
    {
        var d = o.Delivery;
        var riderDelivery = d is { Method: DeliveryMethod.Delivery };
        return new OrderDispatchInfo(
            o.Id, o.Title, o.Status.ToString(), o.CustomerUserId, o.TailorUserId, o.Currency,
            riderDelivery, o.RequiresMaterialPickup, o.Pricing?.RiderShareBps ?? 0,
            d is null ? null : new DispatchPoint(d.TailorLatitude, d.TailorLongitude, "Tailor"),
            Point(o.DeliveryAddress), Point(o.MaterialPickupAddress),
            riderDelivery ? d!.PickupTripMinor : 0, riderDelivery ? d!.PickupDistanceMeters : 0,
            riderDelivery ? d!.DeliveryTripMinor : 0, riderDelivery ? d!.DeliveryDistanceMeters : 0,
            riderDelivery ? d!.PickupRiderBasisMinor : 0, riderDelivery ? d!.DeliveryRiderBasisMinor : 0,
            o.RemakeCount, o.PreferredRiderId);
    }

    private static DispatchPoint? Point(OrderAddress? a) =>
        a is { Latitude: { } lat, Longitude: { } lng } ? new DispatchPoint(lat, lng, a.City) : null;
}
