using TailorFit.BuildingBlocks.Application;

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
