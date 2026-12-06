using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Pricing.Contracts;

namespace TailorFit.Modules.Orders.Application;

/// <summary>A cancelled order gives its free trips back, so the customer can use them on their next order.</summary>
internal sealed class ReleaseFreeTripsOnCancel(IFreeTrips freeTrips) : IOrderStatusChangedHandler
{
    public Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default) =>
        change.ToStatus == nameof(OrderStatus.Cancelled) ? freeTrips.ReleaseAsync(change.OrderId, ct) : Task.CompletedTask;
}
