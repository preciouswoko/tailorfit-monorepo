using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>
/// An order made from a quote and cancelled before it was paid opens its custom request again, so the customer can
/// pick one of the other quotes instead of starting over.
/// </summary>
internal sealed class ReopenCustomRequestOnCancel(
    IOrderRepository orders,
    ICustomRequestRepository customRequests,
    INotificationPublisher notifications,
    TimeProvider clock) : IOrderStatusChangedHandler
{
    private const int MaxAttempts = 3;

    public async Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default)
    {
        if (change.ToStatus != nameof(OrderStatus.Cancelled)
            || change.FromStatus is not (nameof(OrderStatus.Placed) or nameof(OrderStatus.Accepted))) return;

        var order = await orders.FindAsync(change.OrderId, ct);
        if (order?.CustomRequestId is null) return;

        var cancelledByTailor = change.Actor == nameof(OrderActor.Tailor);
        for (var attempt = 1; attempt <= MaxAttempts; attempt++)
        {
            var request = await customRequests.FindAsync(order.CustomRequestId, ct);
            if (request is null || !request.ReopenAfterCancelledOrder(order.Id, cancelledByTailor, clock.GetUtcNow())) return;
            if (!await customRequests.TrySaveChangesAsync(ct)) continue;

            await TellCustomerAsync(request, ct);
            return;
        }

        throw new InvalidOperationException($"Custom request {order.CustomRequestId} kept changing while it was reopened.");
    }

    private Task TellCustomerAsync(CustomRequest request, CancellationToken ct)
    {
        var quotes = request.Quotes.Count(q => q.Status == CustomQuoteStatus.Submitted);
        var next = quotes switch
        {
            0 => "Tailors can send new quotes.",
            1 => "You have 1 quote to choose from.",
            _ => $"You have {quotes} quotes to choose from."
        };
        return notifications.NotifyUserAsync(
            request.CustomerUserId, "Customer", "Your design request is open again", $"\"{request.Title}\" is open again. {next}", ct: ct);
    }
}
