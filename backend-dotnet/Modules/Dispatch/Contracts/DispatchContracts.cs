namespace TailorFit.Modules.Dispatch.Contracts;

/// <summary>
/// A trip offered to the signed-in rider. Areas only: the street address and phone numbers are shown once the rider
/// accepts and is on the order.
/// </summary>
public record RiderTripOfferResponse(
    string OfferId,
    string TripId,
    string OrderId,
    string Kind,
    string FromArea,
    string ToArea,
    long DistanceMeters,
    long RiderPayMinor,
    string Currency,
    DateTimeOffset OfferedAtUtc,
    DateTimeOffset ExpiresAtUtc);

/// <summary>A trip the rider took. <paramref name="RiderPayMinor"/> was fixed when they accepted.</summary>
public record RiderTripResponse(
    string TripId,
    string OrderId,
    string Kind,
    string Status,
    string FromArea,
    string ToArea,
    long DistanceMeters,
    long RiderPayMinor,
    string Currency,
    DateTimeOffset AssignedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? CancelledAtUtc);

/// <summary>The rider's answer to an offer, with the trip when they accepted.</summary>
public record TripOfferAnswerResponse(string OfferId, string Status, RiderTripResponse? Trip);

/// <summary>Everything operations need to follow and fix a trip.</summary>
public record AdminTripResponse(
    string TripId,
    string OrderId,
    string Kind,
    string Status,
    string FromArea,
    string ToArea,
    long DistanceMeters,
    long FeeMinor,
    int RiderShareBps,
    long? RiderPayMinor,
    string Currency,
    string? RiderId,
    string? RiderUserId,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? AssignedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    DateTimeOffset? NextSearchAtUtc,
    IReadOnlyList<TripOfferSummary> Offers);

public record TripOfferSummary(
    string OfferId, string RiderId, string Status, DateTimeOffset OfferedAtUtc, DateTimeOffset ExpiresAtUtc, DateTimeOffset? RespondedAtUtc);

/// <summary>Move a trip to a named rider, or leave <paramref name="RiderId"/> empty to let dispatch find the next one.</summary>
public record ReassignTripRequest(string? RiderId, string? Reason);

/// <summary>
/// A trip a rider finished: the fabric reached the tailor or the garment reached the customer. RiderPayMinor is what
/// they earned, fixed when they accepted the trip.
/// </summary>
public record CompletedTrip(
    string TripId, string OrderId, string Kind, string RiderUserId, long RiderPayMinor, string Currency, DateTimeOffset CompletedAtUtc);

/// <summary>Completed trips, for payments to pay riders (T24). Only trips with a rider and a fixed pay are listed.</summary>
public interface ICompletedTrips
{
    Task<IReadOnlyList<CompletedTrip>> ListForOrderAsync(string orderId, CancellationToken ct = default);

    /// <summary>Trips completed at or after <paramref name="since"/>, oldest first, so a missed earning can be repaired.</summary>
    Task<IReadOnlyList<CompletedTrip>> ListCompletedSinceAsync(DateTimeOffset since, int limit, CancellationToken ct = default);
}

/// <summary>
/// Another module's reaction to a trip being completed (payments books the rider's pay). Runs after the trip is saved.
/// Handlers must be idempotent: a failure is logged, and the owning module repairs it from <see cref="ICompletedTrips"/>.
/// </summary>
public interface ITripCompletedHandler
{
    Task HandleAsync(CompletedTrip trip, CancellationToken ct = default);
}
