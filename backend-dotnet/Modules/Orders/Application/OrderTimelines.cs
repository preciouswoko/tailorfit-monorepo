using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>
/// An order's timeline as one person on it sees it: who moved it and when (naming riders by first name), what they may do
/// next, the dates and exceptions, the collection code and the tailor's photos.
/// </summary>
public sealed class OrderTimelines(IUserDirectory users, IObjectStorage storage, CollectionCodes collection, TimeProvider clock)
{
    public async Task<OrderTimelineResponse> DescribeAsync(Order order, OrderActor viewer, CancellationToken ct = default)
    {
        var riders = await RiderNamesAsync(order, ct);
        return new OrderTimelineResponse(
            order.Id,
            order.Title,
            order.Status.ToString(),
            order.PriceMinor,
            order.Currency,
            order.RequiresMaterialPickup,
            order.CompletionDate,
            OrderTransitions.NextFor(order, viewer).Select(s => s.ToString()).ToList(),
            order.Events.OrderBy(e => e.Sequence).Select(e => ToResponse(e, riders)).ToList(),
            Exceptions(order, viewer),
            await collection.DescribeAsync(order, viewer, ct),
            viewer == OrderActor.Rider ? null : Photos(order));
    }

    private static OrderEventResponse ToResponse(OrderEvent e, IReadOnlyDictionary<string, string> riders) => new(
        e.Sequence, e.FromStatus?.ToString(), e.ToStatus.ToString(),
        (e.RiderUserId is null ? e.Actor : OrderActor.Rider).ToString(), e.Reason, e.OccurredAtUtc,
        e.RiderUserId is { } rider ? riders.GetValueOrDefault(rider) : null);

    private async Task<IReadOnlyDictionary<string, string>> RiderNamesAsync(Order order, CancellationToken ct)
    {
        var ids = order.Events.Select(e => e.RiderUserId).OfType<string>().Distinct().ToList();
        if (ids.Count == 0) return new Dictionary<string, string>();
        return (await users.GetContactsAsync(ids, ct))
            .Where(c => !string.IsNullOrWhiteSpace(c.FullName))
            .ToDictionary(c => c.UserId, c => c.FullName.Trim().Split(' ')[0], StringComparer.Ordinal);
    }

    private List<OrderPhotoResponse> Photos(Order order) => order.Photos
        .OrderBy(p => p.TakenAtUtc)
        .Select(p => new OrderPhotoResponse(
            p.Kind.ToString(), p.TakenAtUtc, p.ObjectKey is { } key && storage.IsConfigured ? storage.CreatePresignedGetUrl(key) : null))
        .ToList();

    private OrderExceptionsResponse Exceptions(Order order, OrderActor viewer) => new(
        order.OriginalCompletionDate,
        order.Extension is { } e
            ? new CompletionExtensionResponse(e.PreviousDate, e.RequestedDate, e.Reason, e.RequestedAtUtc, e.Status.ToString(), e.AnsweredAtUtc)
            : null,
        viewer == OrderActor.Tailor && order.Extension is null && order.RemakeCount == 0 && Order.IsBeingMade(order.Status)
            && order.CompletionDate is { } date && DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime) <= date,
        order.LateSinceUtc,
        order.RemakeCount,
        Math.Max(0, Order.MaxRemakes - order.RemakeCount),
        order.Status == OrderStatus.Delivered && order.DeliveredAtUtc is { } delivered ? delivered + Order.RemakeWindow : null,
        order.CancelledForLateTailor,
        order.RemakeDueDate,
        order.FinishedLate,
        viewer != OrderActor.Rider && order.FabricReturn is { } fabric
            ? new FabricReturnResponse(
                fabric.DueAtUtc, fabric.IsWaiting && !order.HasFabricReturnPhoto, fabric.CollectedAtUtc, fabric.ClosedAtUtc,
                viewer is OrderActor.Tailor or OrderActor.Admin ? fabric.PausesPayouts : null)
            : null);
}
