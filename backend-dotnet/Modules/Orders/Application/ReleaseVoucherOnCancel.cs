using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;
using TailorFit.Modules.Pricing.Contracts;

namespace TailorFit.Modules.Orders.Application;

/// <summary>A cancelled order gives its voucher back, so the customer can use it on their next order.</summary>
internal sealed class ReleaseVoucherOnCancel(IVouchers vouchers) : IOrderStatusChangedHandler
{
    public Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default) =>
        change.ToStatus == nameof(OrderStatus.Cancelled) ? vouchers.ReleaseAsync(change.OrderId, ct) : Task.CompletedTask;
}
