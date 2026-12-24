using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Orders.Domain;

namespace TailorFit.Modules.Orders.Application;

/// <summary>
/// Decides whether the body scan caused an order's remake. The order must use a scan, a remake must have been asked for,
/// and one true body measurement must differ from the scan by more than <see cref="ScanTolerances"/> allows.
/// </summary>
public sealed class ScanFaults(IOrderRepository orders, IMeasurementSets measurements, TimeProvider clock) : IScanFaults
{
    private const double MinCm = 1;
    private const double MaxCm = 300;

    public async Task<Result<ScanFaultFinding>> ConfirmAsync(string orderId, string? measurement, double? actualCm, CancellationToken ct = default)
    {
        if (actualCm is not (>= MinCm and <= MaxCm)) return Error.Validation($"actualCm must be between {MinCm} and {MaxCm}.");
        var order = await orders.FindAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        if (order.RemakeCount == 0) return Error.Conflict("Nobody has asked for a remake of this order.");

        var version = order.MeasurementVersionId is null ? null : await measurements.FindVersionAsync(order.MeasurementVersionId, ct);
        if (version is not { IsEstimate: true }) return Error.Conflict("This order wasn't made from a body scan.");
        if (ScanTolerances.Find(version.Values, measurement) is not { } scan)
            return Error.Validation($"measurement must be one the scan gave: {string.Join(", ", ScanTolerances.Names)}.");

        var offByCm = Math.Round(Math.Abs(scan.ScannedCm - actualCm.Value), 1);
        var finding = new ScanFaultFinding(order.TailorUserId, order.Title, scan.ScannedCm, offByCm, scan.ToleranceCm);
        // Confirmed before: the caller may be finishing what a crash interrupted.
        if (order.ScanFaultAtUtc is not null) return finding;
        if (offByCm <= scan.ToleranceCm)
            return Error.Conflict(
                $"The scan gave {scan.ScannedCm:0.#} cm, {offByCm:0.#} cm from the true size. Up to {scan.ToleranceCm:0.#} cm counts as right, so the scan isn't at fault.");

        order.ConfirmScanFault(clock.GetUtcNow());
        return await orders.TrySaveChangesAsync(ct) ? finding : Error.Conflict(OrderMessages.ChangedConcurrently);
    }
}

/// <summary>When a scanned order needs a remake, tells the tailor and admins to check whether the scan was wrong.</summary>
public sealed class ScanRemakeNotice(IOrderRepository orders, IMeasurementSets measurements, INotificationPublisher notifications)
    : IOrderStatusChangedHandler
{
    public async Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default)
    {
        if (change.ToStatus != nameof(OrderStatus.Rework)) return;
        var order = await orders.FindAsync(change.OrderId, ct);
        if (order is not { HasRiderTrips: true, ScanFaultAtUtc: null, MeasurementVersionId: { } versionId }) return;
        if (await measurements.FindVersionAsync(versionId, ct) is not { IsEstimate: true }) return;

        var link = new NotificationLink(order.Id);
        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Was the body scan wrong?",
            $"\"{order.Title}\" was made from a body scan. If the scan was wrong, TailorFit pays the rider trips for the remake. " +
            "Send support one correct body measurement and a photo of the garment on a tape.", link: link, ct: ct);
        await notifications.NotifyRoleAsync("Admin", "Remake of a scanned order",
            $"Order {order.Id} was made from a body scan and needs a remake. If the scan was wrong, record it on the order so the tailor isn't charged for the rider trips.",
            link: link, ct: ct);
    }
}
