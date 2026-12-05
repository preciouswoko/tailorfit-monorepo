using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Orders.Contracts;

public record OrderEventResponse(
    int Sequence, string? FromStatus, string ToStatus, string Actor, string? Reason, DateTimeOffset OccurredAtUtc);

public record OrderTimelineResponse(
    string OrderId,
    string Title,
    string Status,
    long PriceMinor,
    string Currency,
    bool RequiresMaterialPickup,
    DateOnly? CompletionDate,
    IReadOnlyList<string> NextActions,
    IReadOnlyList<OrderEventResponse> Events);

public record OrderAddressDto(
    string? Line, string? City, string? Region, string? CountryCode, string? PostalCode, string? PhoneNumber, string? Directions);

public record PlaceOrderRequest(
    string? DesignId, string? MeasurementVersionId, OrderAddressDto? DeliveryAddress, OrderAddressDto? MaterialPickupAddress, string? Notes);

public record OrderMeasurementsResponse(
    string VersionId, string SetId, int Number, bool IsEstimate, MeasurementValuesDto Values, string? Notes);

public record OrderSummaryResponse(
    string OrderId,
    string? DesignId,
    string Title,
    string Status,
    string Group,
    long PriceMinor,
    string Currency,
    DateOnly? CompletionDate,
    DateTimeOffset PlacedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <summary>Kind is Garment, Delivery or ServiceFee. AmountMinor already includes TaxMinor.</summary>
public record OrderChargeLine(string Kind, long AmountMinor, long TaxMinor);

public record OrderTaxResponse(string Name, string CountryCode, int RateBps);

/// <summary>What the customer pays, line by line. Prices include tax; TaxMinor is the tax inside TotalMinor.</summary>
public record OrderChargesResponse(
    IReadOnlyList<OrderChargeLine> Lines, long TotalMinor, long TaxMinor, string Currency, int DeliveryLegs, OrderTaxResponse? Tax);

/// <summary>The timeline plus what the caller's role may see: tailors get measurements, riders get addresses.</summary>
public record OrderDetailResponse(
    string OrderId,
    string Title,
    string Status,
    string Group,
    long PriceMinor,
    string Currency,
    bool RequiresMaterialPickup,
    DateOnly? CompletionDate,
    IReadOnlyList<string> NextActions,
    IReadOnlyList<OrderEventResponse> Events,
    string? DesignId,
    string TailorId,
    DateTimeOffset PlacedAtUtc,
    string? Notes,
    OrderMeasurementsResponse? Measurements,
    OrderAddressDto? DeliveryAddress,
    OrderAddressDto? MaterialPickupAddress,
    OrderChargesResponse? Charges);

public record OrderTransitionRequest(string? To, string? Reason, DateOnly? CompletionDate);

/// <summary>
/// How other modules move orders as the platform: payments mark an order Paid (T16), dispatch adds riders and moves
/// logistics states (T20), timers complete delivered orders (T24). The same transition table applies.
/// </summary>
public interface IOrderWorkflow
{
    Task<Result<OrderTimelineResponse>> ApplySystemTransitionAsync(
        string orderId, string toStatus, string? reason = null, CancellationToken ct = default);

    /// <summary>What payments need to know about an order, or null when there is no such order.</summary>
    Task<OrderPaymentInfo?> FindForPaymentAsync(string orderId, CancellationToken ct = default);

    /// <summary>The same for many orders at once (reconciliation). Unknown ids are left out.</summary>
    Task<IReadOnlyList<OrderPaymentInfo>> FindManyForPaymentAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default);

    /// <summary>Lets a rider read the order and move its delivery states.</summary>
    Task<Result<bool>> AddRiderAsync(string orderId, string riderUserId, CancellationToken ct = default);
}

/// <summary>An order as payments see it. <see cref="IsFunded"/> is true from Paid until completion or cancellation.</summary>
/// <param name="TotalMinor">What the customer pays (tax-inclusive); 0 when the order has no checkout snapshot.</param>
/// <param name="TaxMinor">The tax inside <paramref name="TotalMinor"/>, recorded separately in the ledger.</param>
/// <param name="TaxAccount">Which tax the money belongs to, for example "vat:NG"; null when no tax applies.</param>
public record OrderPaymentInfo(
    string OrderId, string CustomerUserId, string TailorUserId, string Title, string Status, bool IsFunded, long PriceMinor, string Currency,
    long TotalMinor, long TaxMinor, string? TaxAccount);
