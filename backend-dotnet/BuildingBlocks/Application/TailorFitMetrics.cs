using System.Diagnostics.Metrics;

namespace TailorFit.BuildingBlocks.Application;

/// <summary>
/// Single application-wide meter (<c>TailorFit</c>) shared by every module.
/// Registered as a singleton backed by <see cref="IMeterFactory"/> so tests and hosts stay isolated.
/// Every tag is low-cardinality (never a user id, order id, or amount).
/// </summary>
public sealed class TailorFitMetrics : IDisposable
{
    public const string MeterName = "TailorFit";

    public static class PaymentStages
    {
        public const string Initialise = "initialise";
        public const string Verify = "verify";
        public const string WebhookSignature = "webhook_signature";
        public const string PayoutTransfer = "payout_transfer";
        public const string Refund = "refund";
    }

    private readonly Counter<long> _paymentsFailed;
    private readonly Counter<long> _paymentsSucceeded;
    private readonly Histogram<double> _dispatchAssignmentDuration;
    private readonly Counter<long> _dispatchOffersExpired;
    private readonly Counter<long> _scansFailed;
    private readonly Counter<long> _ordersLate;
    private int _unassignedTrips;

    public Meter Meter { get; }

    public TailorFitMetrics(IMeterFactory meterFactory)
    {
        Meter = meterFactory.Create(MeterName);

        _paymentsFailed = Meter.CreateCounter<long>(
            "tailorfit.payments.failed",
            unit: "{payment}",
            description: "Number of failed payment, payout, or refund operations.");

        _paymentsSucceeded = Meter.CreateCounter<long>(
            "tailorfit.payments.succeeded",
            unit: "{payment}",
            description: "Number of succeeded payment, payout, or refund operations.");

        _dispatchAssignmentDuration = Meter.CreateHistogram<double>(
            "tailorfit.dispatch.assignment.duration",
            unit: "s",
            description: "Time in seconds from trip creation until a rider accepts.");

        Meter.CreateObservableGauge(
            "tailorfit.dispatch.unassigned",
            () => Volatile.Read(ref _unassignedTrips),
            unit: "{trip}",
            description: "Number of delivery trips currently searching for a rider.");

        _dispatchOffersExpired = Meter.CreateCounter<long>(
            "tailorfit.dispatch.offers.expired",
            unit: "{offer}",
            description: "Number of rider trip offers that expired without an answer.");

        _scansFailed = Meter.CreateCounter<long>(
            "tailorfit.scans.failed",
            unit: "{scan}",
            description: "Number of body scans that failed or timed out.");

        _ordersLate = Meter.CreateCounter<long>(
            "tailorfit.orders.late",
            unit: "{order}",
            description: "Number of orders marked late past their completion date.");
    }

    public void RecordPaymentFailed(string stage) =>
        _paymentsFailed.Add(1, new KeyValuePair<string, object?>("stage", stage));

    public void RecordPaymentSucceeded(string stage) =>
        _paymentsSucceeded.Add(1, new KeyValuePair<string, object?>("stage", stage));

    public void RecordDispatchAssignmentDuration(string tripKind, double seconds) =>
        _dispatchAssignmentDuration.Record(
            Math.Max(0, seconds),
            new KeyValuePair<string, object?>("kind", tripKind));

    public void SetUnassignedTrips(int count) =>
        Volatile.Write(ref _unassignedTrips, Math.Max(0, count));

    public void RecordDispatchOfferExpired() => _dispatchOffersExpired.Add(1);

    public void RecordScanFailed() => _scansFailed.Add(1);

    public void RecordOrderLate() => _ordersLate.Add(1);

    public void Dispose() => Meter.Dispose();
}
