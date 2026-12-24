using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Support.Contracts;

namespace TailorFit.Modules.Orders.Application;

internal static class OrderRefusals
{
    public static Error ToError(OrderRefusal refusal) => refusal.Kind switch
    {
        OrderRefusalKind.NotParticipant => Error.NotFound(),
        OrderRefusalKind.Invalid => Error.Validation(refusal.Message),
        _ => Error.Conflict(refusal.Message)
    };
}

/// <summary>
/// The tailor asks once, before the completion date, for a later date with a reason (T29). The date changes only if the
/// customer accepts; the customer is asked straight away.
/// </summary>
public sealed class RequestCompletionExtension(
    IOrderRepository orders, OrderTimelines timelines, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(
        string tailorUserId, string orderId, RequestExtensionRequest request, CancellationToken ct = default)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.TailorUserId != tailorUserId) return Error.NotFound();

        var now = clock.GetUtcNow();
        if (order.RequestExtension(tailorUserId, request.NewCompletionDate, request.Reason, now) is { } refusal)
            return OrderRefusals.ToError(refusal);
        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        var e = order.Extension!;
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Your tailor asks for more time",
            $"Your tailor asks to move \"{order.Title}\" from {e.PreviousDate:d MMM yyyy} to {e.RequestedDate:d MMM yyyy}: {e.Reason}. " +
            "Open the order to accept or reject. If you reject, the original date stays.",
            link: new NotificationLink(order.Id), ct: ct);
        return await timelines.DescribeAsync(order, OrderActor.Tailor, ct);
    }
}

/// <summary>The customer accepts (the date moves) or rejects (the original date stays) the tailor's request (T29).</summary>
public sealed class AnswerCompletionExtension(
    IOrderRepository orders, OrderTimelines timelines, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<OrderTimelineResponse>> HandleAsync(
        string customerUserId, string orderId, AnswerExtensionRequest request, CancellationToken ct = default)
    {
        if (request.Accept is not { } accept) return Error.Validation("accept is required: true to accept the new date, false to keep the original.");

        var order = await orders.FindAsync(orderId, ct);
        if (order is null || order.CustomerUserId != customerUserId) return Error.NotFound();

        var now = clock.GetUtcNow();
        if (order.AnswerExtension(customerUserId, accept, now) is { } refusal) return OrderRefusals.ToError(refusal);
        if (!await orders.TrySaveChangesAsync(ct)) return Error.Conflict(OrderMessages.ChangedConcurrently);

        var e = order.Extension!;
        var (title, body) = accept
            ? ("New date accepted", $"The customer accepted your new date for \"{order.Title}\": {e.RequestedDate:d MMM yyyy}. Please have it ready by then.")
            : ("New date rejected", $"The customer kept the original date for \"{order.Title}\": {e.PreviousDate:d MMM yyyy}. " +
                "If it isn't ready by then, the customer can cancel with a full refund, and what you were paid for it will be taken from your next payouts.");
        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", title, body, link: new NotificationLink(order.Id), ct: ct);
        return await timelines.DescribeAsync(order, OrderActor.Customer, ct);
    }
}

/// <summary>
/// Runs hourly (T29): an order still being made a day after its final agreed date is marked late, once. The tailor is
/// told to finish, the customer that they may now cancel with a full refund, and admins to keep an eye on it.
/// </summary>
public sealed class LateOrderSweep(
    IOrderRepository orders,
    IOrderQueries queries,
    INotificationPublisher notifications,
    ILogger<LateOrderSweep> logger,
    TailorFitMetrics? metrics = null)
{
    private const int BatchSize = 100;
    private const int MaxPasses = 20;

    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        // A date counts as passed once the day after it, plus the grace, has started.
        var dueBefore = DateOnly.FromDateTime((now - Order.LateGrace).UtcDateTime);
        var marked = 0;
        var seen = new HashSet<string>();
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var ids = (await queries.ListPastCompletionDateAsync(dueBefore, BatchSize, ct)).Where(seen.Add).ToList();
            if (ids.Count == 0) break;
            foreach (var id in ids)
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = id });
                try
                {
                    if (await MarkAsync(id, now, ct))
                    {
                        marked++;
                        metrics?.RecordOrderLate();
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not check order {OrderId} for a missed completion date; will retry next run.", id);
                }
            }
        }
        return marked;
    }

    private async Task<bool> MarkAsync(string orderId, DateTimeOffset now, CancellationToken ct)
    {
        var order = await orders.FindAsync(orderId, ct);
        if (order is null || !order.MarkLate(now) || !await orders.TrySaveChangesAsync(ct)) return false;

        var link = new NotificationLink(order.Id);
        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Order is late",
            $"\"{order.Title}\" was due on {order.DueDate:d MMM yyyy}. Please finish it as soon as you can. " +
            "The customer can now cancel with a full refund, and what you were paid for it would be taken from your next payouts.",
            link: link, ct: ct);
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Your order is late",
            $"Sorry, \"{order.Title}\" wasn't ready by {order.DueDate:d MMM yyyy}. You can keep waiting, or cancel in the app and get a full refund" +
            (order.RequiresMaterialPickup ? ", with your fabric back in the state it is in now." : "."),
            link: link, ct: ct);
        await notifications.NotifyRoleAsync("Admin", "Order late",
            $"Order {order.Id} ({order.Title}) missed its completion date of {order.DueDate:d MMM yyyy}.",
            link: new NotificationLink(order.Id), ct: ct);
        return true;
    }
}

/// <summary>
/// Someone on the order reports the fabric or garment lost or damaged (T29, Ops runbook). A support ticket is opened in
/// their name, the order goes on hold (Disputed) so nothing moves on, and admins are told. Admins then check the handover
/// codes and photos and settle it with a refund, a remake or completion.
/// </summary>
public sealed class FileItemClaim(OrderStateMachine machine, IOrderRepository orders, ISupportDesk support, INotificationPublisher notifications)
{
    public const int MaxDescriptionLength = 2000;
    public static readonly IReadOnlyList<string> Items = ["Fabric", "Garment"];
    public static readonly IReadOnlyList<string> Problems = ["Lost", "Damaged"];

    public async Task<Result<ClaimResponse>> HandleAsync(
        string userId, string role, string orderId, FileClaimRequest request, CancellationToken ct = default)
    {
        var actor = OrderActors.FromRole(role);
        var item = Items.FirstOrDefault(i => string.Equals(i, request.Item?.Trim(), StringComparison.OrdinalIgnoreCase));
        var problem = Problems.FirstOrDefault(p => string.Equals(p, request.Problem?.Trim(), StringComparison.OrdinalIgnoreCase));
        var description = request.Description?.Trim() ?? string.Empty;
        if (item is null) return Error.Validation($"item must be one of {string.Join(", ", Items)}.");
        if (problem is null) return Error.Validation($"problem must be one of {string.Join(", ", Problems)}.");
        if (description.Length is 0 or > MaxDescriptionLength)
            return Error.Validation($"description is required and at most {MaxDescriptionLength} characters: say what happened and when.");

        var order = await orders.FindAsync(orderId, ct);
        if (actor is null or OrderActor.Admin || order is null || !order.IsParticipant(userId, actor.Value)) return Error.NotFound();
        if (!OrderStatuses.IsFunded(order.Status) && order.Status != OrderStatus.Disputed)
            return Error.Conflict("Claims can be made only while the order is under way. For anything else, contact support.");

        var what = $"{item} {problem.ToLowerInvariant()}";
        var ticketId = await support.OpenAsync(userId, role, order.Id, $"Claim: {what} on order {order.Id}", description, ct);

        var status = order.Status.ToString();
        if (order.Status != OrderStatus.Disputed)
        {
            var moved = await machine.MoveAsync(order.Id, nameof(OrderStatus.Disputed), OrderActor.System, null,
                $"{what} reported by the {role.ToLowerInvariant()} (ticket {ticketId}).", null, ct);
            if (moved.IsSuccess) status = moved.Value!.Status;
        }
        else
        {
            await notifications.NotifyRoleAsync("Admin", "Claim on a disputed order",
                $"The {role.ToLowerInvariant()} reported the {what} on order {order.Id}, which is already on hold (ticket {ticketId}).",
                link: new NotificationLink(order.Id), ct: ct);
        }
        return new ClaimResponse(ticketId, order.Id, status);
    }
}
