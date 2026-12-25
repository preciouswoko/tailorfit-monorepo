using TailorFit.BuildingBlocks.Domain;

namespace TailorFit.Modules.Orders.Domain;

/// <summary>
/// An order between a customer and a tailor. Its state changes only through <see cref="Apply"/>, which checks
/// <see cref="OrderTransitions"/> and appends an <see cref="OrderEvent"/>, so the event log is the full history.
/// Prices are in kobo and copied from the design when placed, so later catalogue edits never change them.
/// </summary>
public sealed class Order
{
    public const int MaxTitleLength = 120;
    public const int MaxReasonLength = 500;
    public const int MaxCompletionDays = 365;
    public const int MaxNotesLength = 1000;

    /// <summary>Free remakes a customer may ask for on one order (T29).</summary>
    public const int MaxRemakes = 2;

    /// <summary>How long after delivery the customer may ask for a remake (T29). Matches the escrow timer's default.</summary>
    public static readonly TimeSpan RemakeWindow = TimeSpan.FromDays(3);

    /// <summary>
    /// How long after the promised day ends before the order counts as late and the customer may cancel with a full
    /// refund (T29).
    /// </summary>
    public static readonly TimeSpan LateGrace = TimeSpan.FromHours(24);

    /// <summary>
    /// How long the tailor may take to set a completion date once the work can start. After that the customer may cancel
    /// with a full refund, exactly as for a missed date.
    /// </summary>
    public static readonly TimeSpan TimelineGrace = TimeSpan.FromDays(3);

    /// <summary>Days the tailor has for a remake, counted from the day the garment is back with them.</summary>
    public const int RemakeDays = 7;

    /// <summary>How long the tailor has to hand back the customer's fabric after a cancellation.</summary>
    public static readonly TimeSpan FabricReturnTime = TimeSpan.FromHours(48);

    /// <summary>Photos kept per order; more than any real order needs, so uploads can't pile up.</summary>
    public const int MaxPhotos = 20;

    /// <summary>Wrong collection codes allowed before the code is replaced and collection pauses.</summary>
    public const int MaxCollectionAttempts = 5;

    /// <summary>How long collection pauses after <see cref="MaxCollectionAttempts"/> wrong codes.</summary>
    public static readonly TimeSpan CollectionLockout = TimeSpan.FromMinutes(15);

    /// <summary>States in which the tailor is making the garment and owes it by <see cref="CompletionDate"/>.</summary>
    public static bool IsBeingMade(OrderStatus status) =>
        status is OrderStatus.TimelineIssued or OrderStatus.Cutting or OrderStatus.Sewing or OrderStatus.FittingQC;

    private readonly List<OrderEvent> _events = [];
    private readonly List<OrderRider> _riders = [];
    private readonly List<OrderPhoto> _photos = [];

    private Order() { }

    public string Id { get; private set; } = $"ORD-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomerUserId { get; private set; } = string.Empty;
    public string TailorId { get; private set; } = string.Empty;
    public string TailorUserId { get; private set; } = string.Empty;
    public string? DesignId { get; private set; }
    public string? CustomRequestId { get; private set; }
    public string? CustomQuoteId { get; private set; }
    public string? PreferredRiderId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public long PriceMinor { get; private set; }
    public string Currency { get; private set; } = "NGN";

    /// <summary>True when the customer's own fabric must be collected and taken to the tailor before work starts.</summary>
    public bool RequiresMaterialPickup { get; private set; }

    public OrderStatus Status { get; private set; }

    /// <summary>Where the order was when it was disputed, so an admin can resume it there.</summary>
    public OrderStatus? StatusBeforeDispute { get; private set; }

    /// <summary>The date the tailor promises the garment, set when the timeline is issued; moved only by an extension the customer accepted.</summary>
    public DateOnly? CompletionDate { get; private set; }

    /// <summary>The date first promised when the timeline was issued. Kept as the record when an extension moves <see cref="CompletionDate"/>.</summary>
    public DateOnly? OriginalCompletionDate { get; private set; }

    /// <summary>The tailor's one extension request (T29), if they made one. The customer accepts or rejects it.</summary>
    public CompletionExtension? Extension { get; private set; }

    /// <summary>
    /// When the order was found late: the final agreed date passed, plus <see cref="LateGrace"/>, before the garment was
    /// ready. From then the customer may cancel with a full refund, and the tailor owes back what they were paid.
    /// </summary>
    public DateTimeOffset? LateSinceUtc { get; private set; }

    /// <summary>Remakes asked for so far (T29); at most <see cref="MaxRemakes"/>.</summary>
    public int RemakeCount { get; private set; }

    /// <summary>When the current remake must be ready; null until the garment is back with the tailor.</summary>
    public DateOnly? RemakeDueDate { get; private set; }

    /// <summary>The date the tailor must meet now: the promised date, or the current remake's.</summary>
    public DateOnly? DueDate => RemakeCount == 0 ? CompletionDate : RemakeDueDate;

    /// <summary>
    /// The tailor marked the garment ready only after the order was late. If the photo shows it isn't really finished, the
    /// customer can put the order on hold and an admin can still cancel it with a full refund.
    /// </summary>
    public bool FinishedLate { get; private set; }

    /// <summary>
    /// The tailor is late now, or said the garment was ready only after being late and that is what is disputed. Then the
    /// order can be cancelled at the tailor's cost even though they have the fabric.
    /// </summary>
    public bool TailorAtFault => LateSinceUtc is not null
        || (FinishedLate && Status == OrderStatus.Disputed && StatusBeforeDispute == OrderStatus.ReadyForPickup);

    /// <summary>The customer's fabric going home after a cancellation; null when there is none to return.</summary>
    public FabricReturn? FabricReturn { get; private set; }

    /// <summary>
    /// How many reminders have gone out since the order last moved (<see cref="StalledOrders"/>). Moving the order starts
    /// again from zero.
    /// </summary>
    public int RemindersSent { get; private set; }

    /// <summary>
    /// When an admin confirmed that a wrong body scan caused a remake; null otherwise. TailorFit then pays the rider trips
    /// of every remake of this order, because they all start from the same wrong numbers.
    /// </summary>
    public DateTimeOffset? ScanFaultAtUtc { get; private set; }

    /// <summary>When the garment last reached the customer; a remake can be asked for within <see cref="RemakeWindow"/>.</summary>
    public DateTimeOffset? DeliveredAtUtc { get; private set; }

    /// <summary>
    /// The customer cancelled because the tailor was late (T29): they get everything back, and what the tailor and riders
    /// were already paid from this order is charged to the tailor.
    /// </summary>
    public bool CancelledForLateTailor { get; private set; }

    /// <summary>
    /// The code the customer reads out to the tailor when collecting in person. Set only while a self-pickup order is
    /// ready to collect, new each time it becomes ready, and never shown to the tailor or admins.
    /// </summary>
    public string? CollectionCode { get; private set; }

    public int CollectionCodeFailures { get; private set; }

    /// <summary>Set after too many wrong codes; no collection code is accepted until then.</summary>
    public DateTimeOffset? CollectionLockedUntilUtc { get; private set; }

    public DateTimeOffset PlacedAtUtc { get; private set; }

    /// <summary>
    /// When the customer ticked "I accept": once the tailor has the fabric the order can't be cancelled. Null only for
    /// orders placed before the checkbox existed.
    /// </summary>
    public DateTimeOffset? CancellationTermsAcceptedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Number of events so far; each event's sequence is unique per order.</summary>
    public int LastSequence { get; private set; }

    public IReadOnlyList<OrderEvent> Events => _events;
    public IReadOnlyList<OrderRider> Riders => _riders;
    public IReadOnlyList<OrderPhoto> Photos => _photos;

    public string? MeasurementSetId { get; private set; }

    /// <summary>The exact measurement version ordered with. Versions never change, so the tailor sees these numbers.</summary>
    public string? MeasurementVersionId { get; private set; }

    /// <summary>The design the customer chose from their fabric photo (T38), when the order started from one.</summary>
    public DesignSpec? DesignSpec { get; private set; }

    /// <summary>
    /// Private storage keys of the catalogue design's photos when the order was placed, cover first, so the tailor sees
    /// what the customer picked even if the design changes later. Empty for custom requests, which keep their own photos.
    /// </summary>
    public string[] DesignPhotoObjectKeys { get; private set; } = [];

    /// <summary>Where the customer wants the top to end; null means as in the design.</summary>
    public HemLevel? TopHem { get; private set; }

    /// <summary>Where the customer wants the trousers to end; null means as in the design.</summary>
    public HemLevel? TrouserHem { get; private set; }

    /// <summary>Fit or style notes from the customer, for the tailor.</summary>
    public string? Notes { get; private set; }

    public OrderAddress? DeliveryAddress { get; private set; }

    /// <summary>Where a rider collects the customer's fabric; set only when <see cref="RequiresMaterialPickup"/>.</summary>
    public OrderAddress? MaterialPickupAddress { get; private set; }

    /// <summary>
    /// The customer deleted their account (T41b): their addresses lose the street, phone and pin, and their notes go.
    /// The order itself stays, because TailorFit must keep transaction records.
    /// </summary>
    public void ErasePersonalDetails()
    {
        Notes = null;
        DeliveryAddress = DeliveryAddress?.Anonymised();
        MaterialPickupAddress = MaterialPickupAddress?.Anonymised();
    }

    /// <summary>Commission and rider-fee values in force when the order was placed. Later rule changes never alter it.</summary>
    public OrderPricing? Pricing { get; private set; }

    /// <summary>The customer's checkout: garment, delivery, service fee and the tax inside them. Null only for orders from before T16.</summary>
    public OrderCharges? Charges { get; private set; }

    /// <summary>Delivery method, routes and trip fees at checkout. Null only for orders from before T20a (rider delivery).</summary>
    public OrderDelivery? Delivery { get; private set; }

    /// <summary>True when the customer collects the garment from the tailor instead of a rider delivering it.</summary>
    public bool IsSelfPickup => Delivery?.Method == DeliveryMethod.SelfPickup;

    /// <summary>
    /// True when TailorFit riders carry this order (T20). Their handovers are proven with a code and a photo (T21), so
    /// the fabric arriving and the garment leaving or arriving are recorded by dispatch, never typed in by hand.
    /// </summary>
    public bool HasRiderTrips => Delivery?.Method == DeliveryMethod.Delivery;

    public static Order Place(OrderPlacement placement, DateTimeOffset now)
    {
        CheckDelivery(placement);
        var order = new Order
        {
            CustomerUserId = placement.CustomerUserId,
            TailorId = placement.TailorId,
            TailorUserId = placement.TailorUserId,
            DesignId = placement.DesignId,
            CustomRequestId = placement.CustomRequestId,
            CustomQuoteId = placement.CustomQuoteId,
            PreferredRiderId = string.IsNullOrWhiteSpace(placement.PreferredRiderId) ? null : placement.PreferredRiderId.Trim(),
            Title = placement.Title.Length > MaxTitleLength ? placement.Title[..MaxTitleLength] : placement.Title,
            PriceMinor = placement.PriceMinor,
            MeasurementSetId = placement.MeasurementSetId,
            MeasurementVersionId = placement.MeasurementVersionId,
            Notes = string.IsNullOrWhiteSpace(placement.Notes) ? null : placement.Notes.Trim(),
            DesignSpec = placement.DesignSpec,
            TopHem = placement.TopHem,
            TrouserHem = placement.TrouserHem,
            DesignPhotoObjectKeys = placement.DesignPhotoObjectKeys?.ToArray() ?? [],
            // Copies: the same address object can't be stored twice (an owned value belongs to one place).
            DeliveryAddress = placement.DeliveryAddress with { },
            MaterialPickupAddress = placement.MaterialPickupAddress is null ? null : placement.MaterialPickupAddress with { },
            RequiresMaterialPickup = placement.MaterialPickupAddress is not null,
            Pricing = placement.Pricing,
            Charges = placement.Charges.Checked(),
            Delivery = placement.Delivery,
            Status = OrderStatus.Placed,
            PlacedAtUtc = now,
            CancellationTermsAcceptedAtUtc = now,
            UpdatedAtUtc = now
        };
        order.Append(null, OrderStatus.Placed, OrderActor.Customer, placement.CustomerUserId, null, now);
        return order;
    }

    /// <summary>The delivery snapshot must match the charges: a mismatch is a bug, not user input.</summary>
    private static void CheckDelivery(OrderPlacement placement)
    {
        if (placement.Delivery is not { } delivery) return;
        if (delivery.TotalMinor != placement.Charges.DeliveryFeeMinor || delivery.Trips != placement.Charges.DeliveryLegs)
            throw new InvalidOperationException("Delivery trips don't add up to the delivery charge.");
        if (delivery.HasMaterialPickupTrip != (placement.MaterialPickupAddress is not null))
            throw new InvalidOperationException("A fabric pickup trip needs a pickup address, and the reverse.");
        if (delivery.Method == DeliveryMethod.SelfPickup
            && (placement.MaterialPickupAddress is not null || delivery.Express || placement.Charges.DeliveryExtrasMinor != 0 || !string.IsNullOrWhiteSpace(placement.PreferredRiderId)))
            throw new InvalidOperationException("Self-pickup orders have no rider trips.");
    }

    /// <summary>True when this actor is on the order. Admins and System are on every order.</summary>
    public bool IsParticipant(string userId, OrderActor actor) => actor switch
    {
        OrderActor.Customer => CustomerUserId == userId,
        OrderActor.Tailor => TailorUserId == userId,
        OrderActor.Rider => _riders.Any(r => r.RiderUserId == userId),
        OrderActor.Admin or OrderActor.System => true,
        _ => false
    };

    /// <summary>
    /// Moves the order if the table allows it, records the event and returns null; otherwise returns why not and
    /// changes nothing. <paramref name="actorUserId"/> is null for System. <paramref name="riderUserId"/> names the rider
    /// whose verified handover moved the order, so the timeline can say who it was.
    /// </summary>
    public OrderRefusal? Apply(
        OrderStatus to, OrderActor actor, string? actorUserId, string? reason, DateTimeOffset now, DateOnly? completionDate = null,
        string? riderUserId = null)
    {
        if (actorUserId is not null && !IsParticipant(actorUserId, actor))
            return new OrderRefusal(OrderRefusalKind.NotParticipant, "You are not part of this order.");

        var (rule, refusal) = OrderTransitions.Find(this, to, actor);
        if (rule is null) return new OrderRefusal(OrderRefusalKind.NotAllowed, refusal!);

        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (rule.ReasonRequired && trimmed is null)
            return new OrderRefusal(OrderRefusalKind.Invalid, "Give a reason for this change.");
        if (trimmed?.Length > MaxReasonLength)
            return new OrderRefusal(OrderRefusalKind.Invalid, $"The reason is too long (max {MaxReasonLength} characters).");

        if (to == OrderStatus.TimelineIssued)
        {
            var today = DateOnly.FromDateTime(now.UtcDateTime);
            if (completionDate is null || completionDate <= today || completionDate > today.AddDays(MaxCompletionDays))
                return new OrderRefusal(OrderRefusalKind.Invalid, $"Give a completion date after today and within {MaxCompletionDays} days.");
            CompletionDate = completionDate;
            OriginalCompletionDate = completionDate;
        }

        if (to == OrderStatus.Rework && actor == OrderActor.Customer && DeliveredAtUtc is { } delivered && now > delivered + RemakeWindow)
            return new OrderRefusal(OrderRefusalKind.NotAllowed,
                $"A remake must be asked for within {RemakeWindow.TotalDays:0} days of delivery. Contact support if something is wrong.");

        TrackDeadlines(to, now);
        // A request nobody answered lapses once the tailor has finished: the date no longer matters.
        if (Extension is { Status: ExtensionStatus.Pending } && !IsBeingMade(to) && to != OrderStatus.Disputed)
            Extension = Extension with { Status = ExtensionStatus.Lapsed, AnsweredAtUtc = now };

        if (to == OrderStatus.ReadyForPickup && IsSelfPickup) IssueCollectionCode();
        else ClearCollectionCode();

        var from = Status;
        if (to == OrderStatus.Disputed) StatusBeforeDispute = from;
        else if (from == OrderStatus.Disputed) StatusBeforeDispute = null;

        Status = to;
        UpdatedAtUtc = now;
        RemindersSent = 0;
        Append(from, to, actor, actorUserId, trimmed, now, riderUserId);
        return null;
    }

    /// <summary>What moving to <paramref name="to"/> means for the dates the tailor must meet and for whose fault a cancellation is.</summary>
    private void TrackDeadlines(OrderStatus to, DateTimeOffset now)
    {
        switch (to)
        {
            case OrderStatus.TimelineIssued:
                LateSinceUtc = null;
                break;
            case OrderStatus.ReadyForPickup:
                // A garment coming back from a missed delivery keeps what was known about it.
                if (LateSinceUtc is not null) FinishedLate = true;
                LateSinceUtc = null;
                break;
            case OrderStatus.Delivered:
                DeliveredAtUtc = now;
                LateSinceUtc = null;
                break;
            case OrderStatus.Rework:
                RemakeCount++;
                RemakeDueDate = null;
                LateSinceUtc = null;
                FinishedLate = false;
                break;
            case OrderStatus.Sewing when Status == OrderStatus.Rework:
                RemakeDueDate = DateOnly.FromDateTime(now.UtcDateTime).AddDays(RemakeDays);
                break;
            case OrderStatus.Sewing when Status == OrderStatus.Disputed:
                FinishedLate = false;
                break;
            case OrderStatus.Cancelled:
                CancelledForLateTailor = TailorAtFault;
                var stage = Status == OrderStatus.Disputed ? StatusBeforeDispute ?? Status : Status;
                if (RequiresMaterialPickup && HasRiderTrips && OrderStatuses.TailorHasFabric(stage))
                    FabricReturn = new FabricReturn(now + FabricReturnTime);
                break;
        }
    }

    public void ConfirmScanFault(DateTimeOffset now) => ScanFaultAtUtc ??= now;

    /// <summary>Keeps a photo the tailor uploaded as proof. False when the order already holds <see cref="MaxPhotos"/>.</summary>
    public bool AddPhoto(OrderPhotoKind kind, string objectKey, DateTimeOffset now)
    {
        if (!objectKey.StartsWith(PhotoFolder(kind), StringComparison.Ordinal))
            throw new ArgumentException("The photo doesn't belong to this order.", nameof(objectKey));
        if (_photos.Count >= MaxPhotos) return false;
        _photos.Add(OrderPhoto.Create(Id, kind, objectKey, now));
        return true;
    }

    /// <summary>The storage folder a photo must be uploaded under, so one can't be borrowed from another order.</summary>
    public string PhotoFolder(OrderPhotoKind kind) => $"orders/{Id}/{kind.ToString().ToLowerInvariant()}/";

    /// <summary>True when the tailor has photographed the fabric they are giving back.</summary>
    public bool HasFabricReturnPhoto => _photos.Any(p => p.Kind == OrderPhotoKind.FabricReturn);

    /// <summary>A rider collected the fabric from the tailor, which also ends any pause on the tailor's payouts.</summary>
    public void RecordFabricCollected(DateTimeOffset now)
    {
        if (FabricReturn is { CollectedAtUtc: null } waiting) FabricReturn = waiting with { CollectedAtUtc = now };
    }

    /// <summary>Pauses the tailor's payouts until the fabric is collected; false when there is nothing to wait for.</summary>
    public bool HoldFabricReturn(DateTimeOffset now)
    {
        if (FabricReturn is not { IsWaiting: true, HeldBackAtUtc: null } waiting) return false;
        FabricReturn = waiting with { HeldBackAtUtc = now };
        return true;
    }

    /// <summary>An admin settled the fabric another way (lost, or returned by hand); false when nothing was waiting.</summary>
    public bool CloseFabricReturn(DateTimeOffset now)
    {
        if (FabricReturn is not { IsWaiting: true } waiting) return false;
        FabricReturn = waiting with { ClosedAtUtc = now };
        return true;
    }

    /// <summary>Records that reminder number <paramref name="level"/> went out; false when it already had.</summary>
    public bool Remind(int level)
    {
        if (RemindersSent >= level) return false;
        RemindersSent = level;
        return true;
    }

    /// <summary>
    /// The tailor could have set a completion date for <see cref="TimelineGrace"/> and hasn't: from now the customer may
    /// cancel with a full refund. True only the first time.
    /// </summary>
    public bool MarkTimelineOverdue(DateTimeOffset now)
    {
        if (LateSinceUtc is not null || !IsWaitingForTimeline || now < UpdatedAtUtc + TimelineGrace) return false;
        LateSinceUtc = now;
        return true;
    }

    /// <summary>The tailor has everything they need and only has to set the completion date.</summary>
    public bool IsWaitingForTimeline =>
        Status == OrderStatus.MaterialReceived || (Status == OrderStatus.Paid && !RequiresMaterialPickup);

    /// <summary>
    /// Checks the code the customer read out to the tailor. A wrong code counts against it; the last allowed miss
    /// replaces the code and pauses collection for <see cref="CollectionLockout"/>, so 4 digits can't be guessed.
    /// </summary>
    public CollectionCodeResult CheckCollectionCode(string? code, DateTimeOffset now)
    {
        if (CollectionLockedUntilUtc > now) return CollectionCodeResult.Locked;
        if (CollectionCode is not null && HandoverCode.Matches(CollectionCode, code)) return CollectionCodeResult.Verified;

        if (++CollectionCodeFailures < MaxCollectionAttempts) return CollectionCodeResult.WrongCode;
        IssueCollectionCode();
        CollectionLockedUntilUtc = now + CollectionLockout;
        return CollectionCodeResult.CodeReplaced;
    }

    private void IssueCollectionCode()
    {
        CollectionCode = HandoverCode.NewUnlike(CollectionCode);
        CollectionCodeFailures = 0;
        CollectionLockedUntilUtc = null;
    }

    private void ClearCollectionCode()
    {
        CollectionCode = null;
        CollectionCodeFailures = 0;
        CollectionLockedUntilUtc = null;
    }

    /// <summary>
    /// The tailor asks once, before the promised date, to move it (T29). Nothing changes until the customer accepts.
    /// </summary>
    public OrderRefusal? RequestExtension(string tailorUserId, DateOnly? newDate, string? reason, DateTimeOffset now)
    {
        if (TailorUserId != tailorUserId) return new(OrderRefusalKind.NotParticipant, "You are not part of this order.");
        if (RemakeCount > 0 || !IsBeingMade(Status) || CompletionDate is not { } current)
            return new(OrderRefusalKind.NotAllowed, "You can ask for more time only while you are making the garment.");
        if (Extension is not null)
            return new(OrderRefusalKind.NotAllowed, "You have already asked for more time on this order. Only one extension is allowed.");

        var today = DateOnly.FromDateTime(now.UtcDateTime);
        if (today > current)
            return new(OrderRefusalKind.NotAllowed, "The completion date has passed. Ask for more time before the date, not after it.");
        if (newDate is not { } date || date <= current || date > today.AddDays(MaxCompletionDays))
            return new(OrderRefusalKind.Invalid, $"Give a new date after {current:d MMM yyyy} and within {MaxCompletionDays} days.");

        var trimmed = reason?.Trim();
        if (string.IsNullOrEmpty(trimmed)) return new(OrderRefusalKind.Invalid, "Tell the customer why you need more time.");
        if (trimmed.Length > MaxReasonLength) return new(OrderRefusalKind.Invalid, $"The reason is too long (max {MaxReasonLength} characters).");

        Extension = new CompletionExtension(current, date, trimmed, now, ExtensionStatus.Pending, null);
        UpdatedAtUtc = now;
        return null;
    }

    /// <summary>The customer accepts (the date moves) or rejects (the original date stands) the tailor's request.</summary>
    public OrderRefusal? AnswerExtension(string customerUserId, bool accept, DateTimeOffset now)
    {
        if (CustomerUserId != customerUserId) return new(OrderRefusalKind.NotParticipant, "You are not part of this order.");
        if (Extension is not { Status: ExtensionStatus.Pending } pending)
            return new(OrderRefusalKind.NotAllowed, "There is no request for more time waiting for your answer.");

        Extension = pending with { Status = accept ? ExtensionStatus.Accepted : ExtensionStatus.Rejected, AnsweredAtUtc = now };
        if (accept) CompletionDate = pending.RequestedDate;
        UpdatedAtUtc = now;
        return null;
    }

    /// <summary>
    /// True once the final agreed date and <see cref="LateGrace"/> have passed while the original garment is still
    /// being made and no extension request is waiting for the customer. A remake counts from <see cref="RemakeDueDate"/>.
    /// </summary>
    public bool IsOverdue(DateTimeOffset now) =>
        IsBeingMade(Status) && DueDate is { } date && Extension?.Status != ExtensionStatus.Pending
        && now >= new DateTimeOffset(date.AddDays(1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) + LateGrace;

    /// <summary>Marks the order late; true only the first time, so everyone is told once.</summary>
    public bool MarkLate(DateTimeOffset now)
    {
        if (LateSinceUtc is not null || !IsOverdue(now)) return false;
        LateSinceUtc = now;
        UpdatedAtUtc = now;
        return true;
    }

    /// <summary>Called by dispatch when a rider takes a leg of this order. A rider added twice is kept once.</summary>
    public void AddRider(string riderUserId, DateTimeOffset now)
    {
        if (_riders.All(r => r.RiderUserId != riderUserId)) _riders.Add(OrderRider.Create(Id, riderUserId, now));
    }

    /// <summary>Takes a rider off the order; false when they weren't on it.</summary>
    public bool RemoveRider(string riderUserId) => _riders.RemoveAll(r => r.RiderUserId == riderUserId) > 0;

    private void Append(OrderStatus? from, OrderStatus to, OrderActor actor, string? actorUserId, string? reason, DateTimeOffset now,
        string? riderUserId = null)
    {
        LastSequence++;
        _events.Add(OrderEvent.Record(Id, LastSequence, from, to, actor, actorUserId, reason, now, riderUserId));
    }
}

public enum OrderRefusalKind
{
    /// <summary>The caller has nothing to do with this order.</summary>
    NotParticipant,

    /// <summary>The transition table doesn't allow this move now, or not for this actor.</summary>
    NotAllowed,

    /// <summary>A reason or completion date is missing or wrong.</summary>
    Invalid
}

public sealed record OrderRefusal(OrderRefusalKind Kind, string Message);

/// <summary>One change of an order's state. Append-only: never edited or deleted.</summary>
public sealed class OrderEvent
{
    private OrderEvent() { }

    public string Id { get; private set; } = Guid.NewGuid().ToString("N");
    public string OrderId { get; private set; } = string.Empty;
    public int Sequence { get; private set; }
    public OrderStatus? FromStatus { get; private set; }
    public OrderStatus ToStatus { get; private set; }
    public OrderActor Actor { get; private set; }
    public string? ActorUserId { get; private set; }
    public string? Reason { get; private set; }

    /// <summary>The rider whose verified handover made this move; the move itself is still the platform's (System).</summary>
    public string? RiderUserId { get; private set; }

    public DateTimeOffset OccurredAtUtc { get; private set; }

    internal static OrderEvent Record(
        string orderId, int sequence, OrderStatus? from, OrderStatus to, OrderActor actor, string? actorUserId, string? reason,
        DateTimeOffset now, string? riderUserId = null) => new()
        {
            OrderId = orderId,
            Sequence = sequence,
            FromStatus = from,
            ToStatus = to,
            Actor = actor,
            ActorUserId = actorUserId,
            Reason = reason,
            RiderUserId = riderUserId,
            OccurredAtUtc = now
        };
}

/// <summary>A rider who carries a leg of this order, and so may read its timeline.</summary>
public sealed class OrderRider
{
    private OrderRider() { }

    public string OrderId { get; private set; } = string.Empty;
    public string RiderUserId { get; private set; } = string.Empty;
    public DateTimeOffset AddedAtUtc { get; private set; }

    internal static OrderRider Create(string orderId, string riderUserId, DateTimeOffset now) =>
        new() { OrderId = orderId, RiderUserId = riderUserId, AddedAtUtc = now };
}

public enum OrderPhotoKind
{
    /// <summary>The finished garment, taken when the tailor marks it ready.</summary>
    Ready,

    /// <summary>The customer's fabric in the state it goes home in, after a cancellation.</summary>
    FabricReturn
}

/// <summary>
/// A photo the tailor took as proof, in private object storage and shown through short-lived links only. Deleted under
/// the same schedule as handover photos; the record that it existed stays.
/// </summary>
public sealed class OrderPhoto
{
    private OrderPhoto() { }

    public string Id { get; private set; } = $"PHO-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;
    public OrderPhotoKind Kind { get; private set; }
    public string? ObjectKey { get; private set; }
    public DateTimeOffset TakenAtUtc { get; private set; }

    /// <summary>When the photo was deleted under the retention schedule; <see cref="ObjectKey"/> is then null.</summary>
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    internal static OrderPhoto Create(string orderId, OrderPhotoKind kind, string objectKey, DateTimeOffset now) =>
        new() { OrderId = orderId, Kind = kind, ObjectKey = objectKey, TakenAtUtc = now };
}

/// <summary>
/// The customer's fabric on its way home after a cancellation. <paramref name="HeldBackAtUtc"/> pauses all the tailor's
/// payouts until a rider collects the fabric or an admin closes the return.
/// </summary>
public sealed record FabricReturn(
    DateTimeOffset DueAtUtc, DateTimeOffset? CollectedAtUtc = null, DateTimeOffset? HeldBackAtUtc = null, DateTimeOffset? ClosedAtUtc = null)
{
    public bool IsWaiting => CollectedAtUtc is null && ClosedAtUtc is null;
    public bool PausesPayouts => HeldBackAtUtc is not null && IsWaiting;
}

/// <summary>What happened when the tailor entered a collection code.</summary>
public enum CollectionCodeResult
{
    Verified,
    WrongCode,

    /// <summary>That was the last allowed miss: a new code was issued and collection is paused.</summary>
    CodeReplaced,

    /// <summary>Collection is still paused from earlier wrong codes; this attempt wasn't checked.</summary>
    Locked
}

public enum ExtensionStatus
{
    Pending,
    Accepted,
    Rejected,

    /// <summary>The garment was finished (or the order ended) before the customer answered.</summary>
    Lapsed
}

/// <summary>The tailor's request to move the completion date, and the customer's answer. Kept as the record (T29).</summary>
public sealed record CompletionExtension(
    DateOnly PreviousDate, DateOnly RequestedDate, string Reason, DateTimeOffset RequestedAtUtc, ExtensionStatus Status, DateTimeOffset? AnsweredAtUtc);
