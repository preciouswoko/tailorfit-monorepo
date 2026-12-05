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
    OrderAddressDto? MaterialPickupAddress);

public record OrderTransitionRequest(string? To, string? Reason, DateOnly? CompletionDate);

/// <summary>
/// How other modules move orders as the platform: payments mark an order Paid (T16), dispatch adds riders and moves
/// logistics states (T20), timers complete delivered orders (T24). The same transition table applies.
/// </summary>
public interface IOrderWorkflow
{
    Task<Result<OrderTimelineResponse>> ApplySystemTransitionAsync(
        string orderId, string toStatus, string? reason = null, CancellationToken ct = default);

    /// <summary>Lets a rider read the order and move its delivery states.</summary>
    Task<Result<bool>> AddRiderAsync(string orderId, string riderUserId, CancellationToken ct = default);
}
