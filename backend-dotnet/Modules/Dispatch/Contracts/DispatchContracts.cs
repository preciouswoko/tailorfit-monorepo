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

/// <summary>
/// A trip the rider took. <paramref name="RiderPayMinor"/> was fixed when they accepted. <paramref name="NextHandover"/>
/// is Pickup or Dropoff while the trip is active (null otherwise), or Transfer when another rider still has the goods and
/// must pass them on first; each handover needs the other person's 4-digit code, unless it is the customer's and they
/// turned their PIN off. A photo of the goods is optional. <paramref name="NextHandoverNeedsPin"/>
/// says which (given by the single-trip and handover endpoints). <paramref name="HandoverLockedUntilUtc"/> is set after
/// too many wrong codes. <paramref name="Stops"/> are the pickup and drop-off, in that order, given only while the trip
/// is active (Assigned) and only by the single-trip, accept and handover endpoints; null otherwise.
/// </summary>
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
    DateTimeOffset? CancelledAtUtc,
    string? NextHandover = null,
    DateTimeOffset? PickedUpAtUtc = null,
    DateTimeOffset? DroppedOffAtUtc = null,
    DateTimeOffset? HandoverLockedUntilUtc = null,
    bool? NextHandoverNeedsPin = null,
    IReadOnlyList<RiderTripStopResponse>? Stops = null);

/// <summary>
/// One stop on an active trip, for the rider to find and call the person there. <paramref name="Stage"/> is Pickup or
/// Dropoff, or Transfer for meeting the rider who still has the goods; <paramref name="Party"/> is Customer, Tailor or Rider. A customer stop is the address the customer gave for this
/// order (with its phone number and directions), named after the customer; a tailor stop is their workshop, under their
/// business name, with the tailor's account phone number (null when they gave none). Latitude and longitude are the
/// trip's own pin for the stop, the same point the distance and arrival times use.
/// </summary>
public record RiderTripStopResponse(
    string Stage,
    string Party,
    string Name,
    string AddressLine,
    string City,
    string? Region,
    string CountryCode,
    string? PostalCode,
    string? Directions,
    string? PhoneNumber,
    double Latitude,
    double Longitude);

/// <summary>
/// The customer's PIN setting for their own handovers (fabric pickup, garment drop-off). On by default; when off, the
/// rider just records those handovers, with nothing to enter. The tailor's handovers always need the tailor's PIN.
/// </summary>
public record HandoverPinSettingResponse(bool RequirePin, DateTimeOffset? UpdatedAtUtc);

public record HandoverPinSettingRequest(bool? RequirePin);

/// <summary>An optional photo of the goods at a handover. ContentType is image/jpeg, image/png, image/webp or image/heic.</summary>
public record HandoverPhotoUploadRequest(string? ContentType);

/// <summary>PUT the photo to <paramref name="UploadUrl"/> (valid 15 minutes), then send <paramref name="PhotoKey"/> with the handover.</summary>
public record HandoverPhotoUploadResponse(string PhotoKey, string UploadUrl);

/// <summary>
/// The rider records a handover: the code the other person read out (left out when the customer turned their PIN off
/// for their own handovers), an optional uploaded photo, and where the phone is, if it shares that.
/// </summary>
public record ConfirmHandoverRequest(string? Code, string? PhotoKey, double? Latitude = null, double? Longitude = null);

/// <summary>A recorded handover. PhotoUrl is a short-lived link, given only to people allowed to see that photo.
/// Stage is Pickup, Dropoff or Transfer (one rider passed the goods to another). The rider ids are given to admins only.</summary>
public record HandoverResponse(
    string Stage, DateTimeOffset RecordedAtUtc, string? PhotoUrl, string? RiderUserId = null, string? FromRiderUserId = null);

/// <summary>
/// Goods the signed-in rider still has after our team gave the trip to someone else. They read <paramref name="Code"/> out
/// when they pass the goods on. The other rider's first name and phone are null until one has taken the trip.
/// </summary>
public record GoodsToPassOnResponse(
    string TripId, string OrderId, string Kind, string Code, string? NextRiderName, string? NextRiderPhone);

/// <summary>Where the rider was at their last ping. IsStale is true when that is more than 20 seconds old.</summary>
public record RiderLocationResponse(double Latitude, double Longitude, DateTimeOffset RecordedAtUtc, int AgeSeconds, bool IsStale);

/// <summary>
/// When the rider should reach their next stop (Toward is Pickup or Dropoff). Source is Route (road route with
/// traffic) or Estimate (straight line, when no route could be had).
/// </summary>
public record TripEtaResponse(string Toward, long DistanceMeters, int DurationSeconds, DateTimeOffset ArrivesAtUtc, string Source);

/// <summary>
/// One trip as the customer, tailor or admin follows it. Stage is FindingRider, HeadingToPickup, HeadingToDropoff,
/// Completed or Cancelled. HandoverCode is the 4-digit code the caller reads out to the rider at their next handover
/// on this trip (null when they have none). The rider's position is shown only to those allowed to see it (the tailor
/// only while the rider comes to collect a garment); the ETA only to the person the rider is heading to, and the customer.
/// </summary>
public record TripTrackingResponse(
    string TripId,
    string Kind,
    string Status,
    string Stage,
    string? RiderVehicleType,
    string? HandoverCode,
    RiderLocationResponse? RiderLocation,
    TripEtaResponse? Eta,
    DateTimeOffset? PickedUpAtUtc,
    DateTimeOffset? CompletedAtUtc,
    IReadOnlyList<HandoverResponse> Handovers,
    bool AwaitingCustomer = false,
    DateTimeOffset? SearchStartsAtUtc = null,
    DateTimeOffset? CustomerUnavailableAtUtc = null,
    bool ReturningToTailor = false);

/// <summary>
/// The customer chooses when the rider should come after a missed handover (T29). Null or a past time means now; at most
/// 14 days ahead.
/// </summary>
public record RescheduleTripRequest(DateTimeOffset? StartAtUtc);

/// <summary>The rider reports that the customer isn't there (T29). Their position proves they are at the stop.</summary>
public record CustomerUnavailableRequest(double? Latitude, double? Longitude, string? Note);

/// <summary>
/// Live tracking for one order: its trips, oldest first. Live updates arrive over SignalR as TripLocation.
/// <paramref name="CustomerPinRequired"/> is whether the customer's handovers need their PIN (their setting).
/// </summary>
public record OrderTrackingResponse(string OrderId, string OrderStatus, IReadOnlyList<TripTrackingResponse> Trips, bool CustomerPinRequired = true);

/// <summary>
/// The SignalR TripLocation event, sent to each person following a trip whenever the rider's phone reports a position
/// (at most every 10 seconds). Latitude and longitude are null for someone who may see only the arrival time.
/// </summary>
public record TripLocationEvent(
    string OrderId, string TripId, string Kind, string Stage, double? Latitude, double? Longitude, DateTimeOffset RecordedAtUtc,
    TripEtaResponse? Eta);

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
    IReadOnlyList<TripOfferSummary> Offers,
    DateTimeOffset? PickedUpAtUtc = null,
    DateTimeOffset? HandoverLockedUntilUtc = null,
    IReadOnlyList<HandoverResponse>? Handovers = null,
    string? GoodsWithRiderUserId = null);

public record TripOfferSummary(
    string OfferId, string RiderId, string Status, DateTimeOffset OfferedAtUtc, DateTimeOffset ExpiresAtUtc, DateTimeOffset? RespondedAtUtc);

/// <summary>
/// Move a trip to a named rider, or leave <paramref name="RiderId"/> empty to let dispatch find the next one. Once the goods
/// were collected, the new rider takes them with the first rider's code. <paramref name="GoodsAlreadyPassed"/> skips
/// that when the named rider is known to have them already, for example because the first rider's phone broke.
/// </summary>
public record ReassignTripRequest(string? RiderId, string? Reason, bool GoodsAlreadyPassed = false);

/// <summary>
/// A trip a rider finished: the fabric reached the tailor or the garment reached the customer. RiderPayMinor is what
/// they earned, fixed when they accepted the trip.
/// </summary>
public record CompletedTrip(
    string TripId, string OrderId, string Kind, string RiderUserId, long RiderPayMinor, string Currency, DateTimeOffset CompletedAtUtc,
    bool ChargedToTailor = false);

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

/// <summary>
/// Who held an order's fabric on one trip, from the verified handovers: the rider who confirmed the pickup (with the
/// PIN) held it until the drop-off was confirmed. <paramref name="RiderUserId"/> is the pickup rider, or the assigned
/// rider when nobody has collected yet. <paramref name="HolderUserIds"/> lists every rider who held the goods, in order,
/// when they passed from one rider to another on the way.
/// </summary>
public record TripCustody(
    string TripId, string Kind, string Status, string? RiderUserId, DateTimeOffset? PickedUpAtUtc, DateTimeOffset? DroppedOffAtUtc,
    IReadOnlyList<string>? HolderUserIds = null);

/// <summary>An order's trips as custody records, for admins deciding who was at fault for damaged fabric.</summary>
public interface IFabricCustody
{
    /// <summary>The order's trips, oldest first; empty for self-pickup orders and orders without trips.</summary>
    Task<IReadOnlyList<TripCustody>> ListForOrderAsync(string orderId, CancellationToken ct = default);
}

/// <summary>
/// Another module's reason to keep an order's handover photos past the 90-day retention period (T41), such as an
/// open support ticket or an unpaid fabric damage invoice. Every registered hold is asked; any one keeps the photos.
/// </summary>
public interface IHandoverPhotoHold
{
    /// <summary>The ids among <paramref name="orderIds"/> whose handover photos must be kept for now.</summary>
    Task<IReadOnlySet<string>> HeldOrderIdsAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default);
}
