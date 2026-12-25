using TailorFit.Modules.DesignIdeas.Contracts;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Orders.Contracts;

/// <summary>
/// One step of an order. Actor is Customer, Tailor, Rider, Admin or System; a move made by a rider's verified handover says
/// Rider, with their first name in <paramref name="ActorName"/> (null for everyone else).
/// </summary>
public record OrderEventResponse(
    int Sequence, string? FromStatus, string ToStatus, string Actor, string? Reason, DateTimeOffset OccurredAtUtc, string? ActorName = null);

/// <summary>
/// A photo the tailor took as proof. Kind is Ready (the finished garment) or FabricReturn (the fabric going home). Url is a
/// short-lived link, null once the photo was deleted under the retention schedule.
/// </summary>
public record OrderPhotoResponse(string Kind, DateTimeOffset TakenAtUtc, string? Url);

/// <summary>The tailor asks for an upload link. Kind is Ready or FabricReturn.</summary>
public record OrderPhotoUploadRequest(string? Kind, string? ContentType);

/// <summary>PUT the photo to <paramref name="UploadUrl"/> (valid 15 minutes), then send <paramref name="PhotoKey"/>.</summary>
public record OrderPhotoUploadResponse(string PhotoKey, string UploadUrl);

/// <summary>The tailor's uploaded photo of the fabric they are giving back.</summary>
public record FabricReturnPhotoRequest(string? PhotoKey);

/// <summary>
/// The customer's fabric going home after a cancellation. <paramref name="PhotoNeeded"/> until the tailor photographs it.
/// <paramref name="PayoutsPaused"/> is given to the tailor and admins only.
/// </summary>
public record FabricReturnResponse(
    DateTimeOffset DueAtUtc, bool PhotoNeeded, DateTimeOffset? CollectedAtUtc, DateTimeOffset? ClosedAtUtc, bool? PayoutsPaused);

/// <summary>An admin pauses the tailor's payouts until the fabric is collected, or closes the return. Action: PausePayouts or Close.</summary>
public record ChangeFabricReturnRequest(string? Action, string? Reason);

public record OrderTimelineResponse(
    string OrderId,
    string Title,
    string Status,
    long PriceMinor,
    string Currency,
    bool RequiresMaterialPickup,
    DateOnly? CompletionDate,
    IReadOnlyList<string> NextActions,
    IReadOnlyList<OrderEventResponse> Events,
    OrderExceptionsResponse? Exceptions = null,
    CollectionResponse? Collection = null,
    IReadOnlyList<OrderPhotoResponse>? Photos = null);

/// <summary>
/// Collecting in person: set only while a self-pickup order is ready to collect. <paramref name="CodeRequired"/> is the
/// customer's own setting. <paramref name="Code"/> is what the customer reads out to the tailor, shown to the customer only.
/// </summary>
public record CollectionResponse(bool CodeRequired, string? Code);

/// <summary>
/// T29: deadlines, the tailor's one extension request, lateness and remakes, for the apps to show and act on.
/// <paramref name="LateSinceUtc"/> set means the customer may cancel with a full refund. <paramref name="FinishedLate"/>: the
/// garment was marked ready only after that, so an order whose photo shows it unfinished can still be cancelled by an admin.
/// <paramref name="RemakeDueDate"/> is when the current remake must be ready.
/// </summary>
public record OrderExceptionsResponse(
    DateOnly? OriginalCompletionDate,
    CompletionExtensionResponse? Extension,
    bool CanRequestExtension,
    DateTimeOffset? LateSinceUtc,
    int RemakesUsed,
    int RemakesLeft,
    DateTimeOffset? RemakeAllowedUntilUtc,
    bool CancelledForLateTailor,
    DateOnly? RemakeDueDate = null,
    bool FinishedLate = false,
    FabricReturnResponse? FabricReturn = null);

/// <summary>Status is Pending, Accepted, Rejected or Lapsed (the garment was finished before the customer answered).</summary>
public record CompletionExtensionResponse(
    DateOnly PreviousDate, DateOnly RequestedDate, string Reason, DateTimeOffset RequestedAtUtc, string Status, DateTimeOffset? AnsweredAtUtc);

/// <summary>The tailor asks once, before the completion date, to move it. Reason required.</summary>
public record RequestExtensionRequest(DateOnly? NewCompletionDate, string? Reason);

/// <summary>The customer's answer to the tailor's extension request.</summary>
public record AnswerExtensionRequest(bool? Accept);

/// <summary>A lost or damaged item (T29). Item: Fabric or Garment. Problem: Lost or Damaged.</summary>
public record FileClaimRequest(string? Item, string? Problem, string? Description);

/// <summary>The support ticket opened for the claim, and the order's status (Disputed while an admin looks into it).</summary>
public record ClaimResponse(string TicketId, string OrderId, string OrderStatus);

/// <summary>An address. Latitude and longitude come from the pin the customer drops; rider trips need them.</summary>
public record OrderAddressDto(
    string? Line, string? City, string? Region, string? CountryCode, string? PostalCode, string? PhoneNumber, string? Directions,
    double? Latitude = null, double? Longitude = null);

/// <param name="DeliveryMethod">Delivery (a TailorFit rider, the default) or SelfPickup (the customer collects from the tailor).</param>
/// <param name="Express">Express delivery, for an extra fee.</param>
/// <param name="VoucherCode">One voucher to take off the price. A code the customer can't use is refused with the reason.</param>
/// <param name="TopHem">Where the top should end: Waist, Hip, MidThigh, Knee, Calf, Ankle or Floor. Null: as in the design.</param>
/// <param name="TrouserHem">Where the trousers should end: Knee, Calf, Ankle or Floor. Null: as in the design.</param>
public record PlaceOrderRequest(
    string? DesignId, string? MeasurementVersionId, OrderAddressDto? DeliveryAddress, OrderAddressDto? MaterialPickupAddress, string? Notes,
    string? DeliveryMethod = null, bool Express = false, bool AcceptCancellationTerms = false, string? CustomQuoteId = null,
    string? PreferredRiderId = null, string? DesignIdeaId = null, string? VoucherCode = null,
    string? TopHem = null, string? TrouserHem = null);

public record OrderMeasurementsResponse(
    string VersionId,
    string SetId,
    int Number,
    bool IsEstimate,
    MeasurementValuesDto Values,
    string? Notes,
    string? SetName = null,
    string? Relationship = null,
    string? Gender = null,
    IReadOnlyList<UnusualMeasurementResponse>? Unusual = null);

/// <summary>
/// The lengths the customer chose as a style. The centimetres are worked out from a scan (top: nape to hem; trousers:
/// natural waist to hem) and null for typed measurements, whose lengths already end at the hem the customer wants.
/// </summary>
public record OrderLengthsResponse(string? TopHem, double? TopLengthCm, string? TrouserHem, double? TrouserLengthCm);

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
    DateTimeOffset UpdatedAtUtc,
    string? CustomRequestId = null,
    string? CustomQuoteId = null,
    string? PreferredRiderId = null);

/// <summary>
/// Kind is Garment, Delivery, ServiceFee, DeliveryExtras (the refundable buffer, never taxed) or Discount (a voucher; both
/// amounts are negative). AmountMinor already includes TaxMinor.
/// </summary>
public record OrderChargeLine(string Kind, long AmountMinor, long TaxMinor);

public record OrderTaxResponse(string Name, string CountryCode, int RateBps);

/// <summary>What the customer pays, line by line. Prices include tax; TaxMinor is the tax inside TotalMinor.</summary>
public record OrderChargesResponse(
    IReadOnlyList<OrderChargeLine> Lines, long TotalMinor, long TaxMinor, string Currency, int DeliveryLegs, OrderTaxResponse? Tax,
    OrderDeliveryResponse? Delivery = null, string? VoucherCode = null);

/// <summary>One rider trip the customer pays for. Kind is Delivery (tailor to customer) or MaterialPickup (fabric to tailor).</summary>
public record OrderDeliveryTripResponse(
    string Kind, long DistanceMeters, int DurationSeconds, long BaseMinor, long DistanceFeeMinor, long HandlingMinor, long ExpressMinor,
    long LongDistanceMinor, long TotalMinor, string? FreeTrip = null);

/// <summary>
/// The delivery breakdown. Method is Delivery or SelfPickup (no trips, no fee). TotalMinor is the trip fees;
/// ExtrasBufferMinor is held on top for delivery extras and refunded when unused, as ExtrasPolicy tells the customer.
/// </summary>
public record OrderDeliveryResponse(
    string Method, bool Express, IReadOnlyList<OrderDeliveryTripResponse> Trips, long TotalMinor, long ExtrasBufferMinor, string? ExtrasPolicy);

/// <summary>
/// The timeline plus what the caller's role may see: tailors get measurements, riders get addresses.
/// <paramref name="DesignPhotoUrls"/> are short-lived links to the photos of what the customer picked, cover first: the
/// catalogue design's photos when they ordered, or their own custom request photos. Riders get none.
/// </summary>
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
    OrderChargesResponse? Charges,
    string DeliveryMethod = "Delivery",
    DateTimeOffset? CancellationTermsAcceptedAtUtc = null,
    string? CustomRequestId = null,
    string? CustomQuoteId = null,
    string? PreferredRiderId = null,
    DesignSpecResponse? DesignSpec = null,
    OrderTailorVoucherResponse? TailorVoucher = null,
    IReadOnlyList<string>? DesignPhotoUrls = null,
    OrderLengthsResponse? Lengths = null,
    DateTimeOffset? ScanFaultAtUtc = null,
    long? GiftCreditMinor = null,
    string? GiftPayerName = null,
    long? BalanceDueMinor = null);

/// <summary>
/// Shown to the tailor when the customer used one of the tailor's own codes: the discount comes out of their share.
/// </summary>
public record OrderTailorVoucherResponse(string Code, long DiscountMinor);

/// <param name="CollectionCode">The customer's 4-digit code, when the tailor records that the customer collected the garment.</param>
/// <param name="PhotoKey">The uploaded photo of the finished garment, when the tailor marks it ready.</param>
public record OrderTransitionRequest(
    string? To, string? Reason, DateOnly? CompletionDate, string? CollectionCode = null, string? PhotoKey = null);

/// <summary>The customer's fabric going home after a cancellation, for dispatch (which collects it) and payments (which pauses payouts).</summary>
public interface IFabricReturns
{
    /// <summary>True when the tailor still has to photograph the fabric before a rider takes it.</summary>
    Task<bool> NeedsPhotoAsync(string orderId, CancellationToken ct = default);

    /// <summary>A rider collected the fabric from the tailor. Safe to call again.</summary>
    Task RecordCollectedAsync(string orderId, CancellationToken ct = default);

    /// <summary>An order whose fabric this tailor held on to for too long, or null. Their payouts wait until it is collected.</summary>
    Task<string?> FindHeldBackOrderAsync(string tailorUserId, CancellationToken ct = default);
}

/// <summary>A photo proving who had the goods and in what state, still in storage, with the order it belongs to.</summary>
public sealed record HandoverPhoto(string HandoverId, string OrderId, string PhotoObjectKey, DateTimeOffset RecordedAtUtc);

/// <summary>Where the retention sweep got to, so photos that must be kept don't block the ones behind them.</summary>
public sealed record HandoverPhotoCursor(DateTimeOffset RecordedAtUtc, string HandoverId);

/// <summary>
/// One place such photos are recorded: riders' handovers (dispatch) and the tailor's own photos (orders). They share one
/// retention schedule, run by dispatch.
/// </summary>
public interface IHandoverPhotoStore
{
    /// <summary>Untracked, oldest first: photos recorded before <paramref name="recordedBefore"/>, after <paramref name="after"/>.</summary>
    Task<IReadOnlyList<HandoverPhoto>> ListAsync(DateTimeOffset recordedBefore, HandoverPhotoCursor? after, int limit, CancellationToken ct = default);

    /// <summary>Clears the photo key and records when it was deleted.</summary>
    Task MarkDeletedAsync(IReadOnlyCollection<string> handoverIds, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>Whether a customer wants their code asked for when they collect from the tailor. Dispatch owns the setting.</summary>
public interface ICollectionCodeSetting
{
    Task<bool> CustomerRequiresPinAsync(string customerUserId, CancellationToken ct = default);
}

/// <summary>
/// How other modules move orders as the platform: payments mark an order Paid (T16), dispatch adds riders and moves
/// logistics states (T20), timers complete delivered orders (T24). The same transition table applies.
/// </summary>
public interface IOrderWorkflow
{
    Task<Result<OrderTimelineResponse>> ApplySystemTransitionAsync(
        string orderId, string toStatus, string? reason = null, CancellationToken ct = default);

    /// <summary>Moves an order because this rider's handover was verified; the timeline names the rider.</summary>
    Task<Result<OrderTimelineResponse>> ApplyRiderHandoverAsync(
        string orderId, string toStatus, string riderUserId, CancellationToken ct = default);

    /// <summary>What payments need to know about an order, or null when there is no such order.</summary>
    Task<OrderPaymentInfo?> FindForPaymentAsync(string orderId, CancellationToken ct = default);

    /// <summary>The same for many orders at once (reconciliation). Unknown ids are left out.</summary>
    Task<IReadOnlyList<OrderPaymentInfo>> FindManyForPaymentAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default);

    /// <summary>
    /// Orders still Delivered (the customer hasn't confirmed receipt or asked for changes) since before
    /// <paramref name="deliveredBefore"/>, oldest first, so the escrow timer can complete them (T24).
    /// </summary>
    Task<IReadOnlyList<string>> ListDeliveredBeforeAsync(DateTimeOffset deliveredBefore, int limit, CancellationToken ct = default);

    /// <summary>Lets a rider read the order and move its delivery states.</summary>
    Task<Result<bool>> AddRiderAsync(string orderId, string riderUserId, CancellationToken ct = default);

    /// <summary>Takes a rider off the order (for example after an admin reassigns their trip), so they can no longer read it.</summary>
    Task<Result<bool>> RemoveRiderAsync(string orderId, string riderUserId, CancellationToken ct = default);

    /// <summary>What dispatch needs to plan an order's rider trips, or null when there is no such order.</summary>
    Task<OrderDispatchInfo?> FindForDispatchAsync(string orderId, CancellationToken ct = default);

    /// <summary>
    /// The customer's street addresses a rider on this order needs (copied onto the order at checkout), or null when
    /// there is no such order. Only for the rider's own trip screen: never measurements, notes or prices.
    /// </summary>
    Task<OrderStopAddresses?> FindStopAddressesAsync(string orderId, CancellationToken ct = default);

    /// <summary>
    /// Rider-delivery orders at a point where a trip is due or under way (Paid with fabric to collect, MaterialPickup,
    /// ReadyForPickup, OutForDelivery), oldest first, so dispatch can repair a trip it missed.
    /// </summary>
    Task<IReadOnlyList<string>> ListAwaitingRidersAsync(int limit, int skip = 0, CancellationToken ct = default);

    /// <summary>Number of completed orders for this customer grouped by assigned rider user id.</summary>
    Task<IReadOnlyDictionary<string, int>> CountCompletedOrdersByRiderUserAsync(string customerUserId, CancellationToken ct = default);

    /// <summary>Ids of every order this customer placed, in any status (T41b account deletion).</summary>
    Task<IReadOnlyList<string>> ListCustomerOrderIdsAsync(string customerUserId, CancellationToken ct = default);
}

/// <summary>One of a customer's orders for a design. <paramref name="IsPaid"/> stays true after completion.</summary>
public record CustomerDesignOrder(
    string OrderId, string DesignId, string Title, string Status, bool IsPaid, long TotalMinor, string Currency, DateTimeOffset PlacedAtUtc);

/// <summary>A customer's orders by design, so their wishlist can show which items are ordered, payable or paid.</summary>
public interface ICustomerDesignOrders
{
    /// <summary>The customer's orders for these designs that weren't cancelled, newest first.</summary>
    Task<IReadOnlyList<CustomerDesignOrder>> ListAsync(
        string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default);
}

/// <summary>
/// An order as dispatch sees it. Trip fees are what the customer pays, frozen at checkout. The rider's pay for each
/// trip is <paramref name="RiderShareBps"/> of its rider basis (the tariff fee), so a free trip still pays the rider. Coordinates are null when the order has no delivery snapshot (before T20a).
/// <paramref name="FabricToReturn"/>: cancelled with the customer's fabric still at the tailor. <paramref name="FabricReturnClosed"/>:
/// an admin settled that another way, so no rider is needed.
/// </summary>
public record OrderDispatchInfo(
    string OrderId, string Title, string Status, string CustomerUserId, string TailorUserId, string Currency,
    bool IsRiderDelivery, bool RequiresMaterialPickup, int RiderShareBps,
    DispatchPoint? Tailor, DispatchPoint? Customer, DispatchPoint? FabricPickup,
    long PickupTripMinor, long PickupDistanceMeters, long DeliveryTripMinor, long DeliveryDistanceMeters,
    long PickupRiderBasisMinor, long DeliveryRiderBasisMinor, int RemakeCount = 0, string? PreferredRiderId = null,
    bool FabricToReturn = false, bool FabricReturnClosed = false);

/// <summary>A customer's address as the order keeps it. The phone number is the one given for that address.</summary>
public record OrderStopAddress(
    string Line, string City, string? Region, string CountryCode, string? PostalCode, string PhoneNumber, string? Directions);

/// <summary>
/// Where the customer's side of each trip happens: <paramref name="FabricPickup"/> (null when the order has no fabric
/// to collect) and <paramref name="Delivery"/> (null for orders placed before addresses were required).
/// </summary>
public record OrderStopAddresses(
    string OrderId, string CustomerUserId, string TailorUserId, OrderStopAddress? FabricPickup, OrderStopAddress? Delivery);

/// <summary>A place on the map with the area name riders see before they accept.</summary>
public record DispatchPoint(double Latitude, double Longitude, string Area);

/// <summary>Published after an order's state change is saved. Handlers run in the same request, after the change.</summary>
public record OrderStatusChanged(string OrderId, string FromStatus, string ToStatus, string Actor);

/// <summary>
/// Another module's reaction to an order changing state (dispatch creates trips). Handlers must be idempotent: a
/// failure is logged and the owning module repairs it on its own schedule, so the order change itself always stands.
/// </summary>
public interface IOrderStatusChangedHandler
{
    Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default);
}

/// <summary>What the check of a scanned order found: how far one scanned measurement was from the true one.</summary>
public record ScanFaultFinding(string TailorUserId, string Title, double ScannedCm, double OffByCm, double ToleranceCm);

/// <summary>For payments: decides and records that a wrong body scan caused an order's remake.</summary>
public interface IScanFaults
{
    /// <summary>Fails unless the true measurement shows the scan was off by more than its tolerance. Safe to repeat.</summary>
    Task<Result<ScanFaultFinding>> ConfirmAsync(string orderId, string? measurement, double? actualCm, CancellationToken ct = default);
}

/// <summary>An order as payments see it. <see cref="IsFunded"/> is true from Paid until completion or cancellation.</summary>
/// <param name="TotalMinor">What the customer pays (tax-inclusive); 0 when the order has no checkout snapshot.</param>
/// <param name="TaxMinor">The tax inside <paramref name="TotalMinor"/>, recorded separately in the ledger.</param>
/// <param name="TaxAccount">Which tax the money belongs to, for example "vat:NG"; null when no tax applies.</param>
/// <param name="Split">How the checkout splits between the tailor, riders and TailorFit; null for orders from before T16.</param>
public record OrderPaymentInfo(
    string OrderId, string CustomerUserId, string TailorUserId, string Title, string Status, bool IsFunded, long PriceMinor, string Currency,
    long TotalMinor, long TaxMinor, string? TaxAccount, OrderMoneySplit? Split = null, bool CancelledForLateTailor = false,
    DateTimeOffset? LastChangedAtUtc = null, bool ScanAtFault = false, string? DesignId = null);

/// <summary>
/// The parts of an order's checkout and the shares frozen when it was placed (T15a), for escrow release (T24). Every
/// amount is tax-inclusive with its tax given beside it. <paramref name="DeliveryExtrasMinor"/> is the refundable
/// buffer, never taxed. <paramref name="TailorDiscountMinor"/> is what the tailor's own voucher took off, before tax: it
/// comes out of their share.
/// </summary>
public record OrderMoneySplit(
    long GarmentMinor, long GarmentTaxMinor, long DeliveryFeeMinor, long DeliveryTaxMinor, long ServiceFeeMinor, long ServiceFeeTaxMinor,
    long DeliveryExtrasMinor, int TailorShareBps, long TailorDiscountMinor = 0);

/// <summary>A person on an order, as the admin orders table shows them.</summary>
public record AdminOrderParty(string UserId, string? FullName);

/// <summary>A person on an order with the details support needs to reach them. Admin only.</summary>
public record AdminOrderContact(string UserId, string? FullName, string? Email, string? PhoneNumber);

/// <summary>
/// One row of the admin orders table: stage, the people on the order and what the customer pays.
/// <paramref name="TotalMinor"/> is 0 for orders placed before checkout snapshots.
/// </summary>
public record AdminOrderSummaryResponse(
    string OrderId,
    string Title,
    string Status,
    string Group,
    string? StatusBeforeDispute,
    AdminOrderParty Customer,
    AdminOrderParty Tailor,
    IReadOnlyList<AdminOrderParty> Riders,
    long PriceMinor,
    long TotalMinor,
    string Currency,
    string DeliveryMethod,
    DateTimeOffset PlacedAtUtc,
    DateTimeOffset UpdatedAtUtc);

/// <summary>
/// Everything operations need on one order: the full detail an admin may see (measurements, addresses, charges,
/// timeline and the moves an admin can make now) plus who is on it and how to reach them.
/// </summary>
public record AdminOrderDetailResponse(
    OrderDetailResponse Order,
    string? StatusBeforeDispute,
    AdminOrderContact Customer,
    AdminOrderContact Tailor,
    IReadOnlyList<AdminOrderContact> Riders);
