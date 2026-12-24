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

    /// <summary>Wrong collection codes allowed before the code is replaced and collection pauses.</summary>
    public const int MaxCollectionAttempts = 5;

    /// <summary>How long collection pauses after <see cref="MaxCollectionAttempts"/> wrong codes.</summary>
    public static readonly TimeSpan CollectionLockout = TimeSpan.FromMinutes(15);

    /// <summary>States in which the tailor is making the garment and owes it by <see cref="CompletionDate"/>.</summary>
    public static bool IsBeingMade(OrderStatus status) =>
        status is OrderStatus.TimelineIssued or OrderStatus.Cutting or OrderStatus.Sewing or OrderStatus.FittingQC;

    private readonly List<OrderEvent> _events = [];
    private readonly List<OrderRider> _riders = [];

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

    public string? MeasurementSetId { get; private set; }

    /// <summary>The exact measurement version ordered with. Versions never change, so the tailor sees these numbers.</summary>
    public string? MeasurementVersionId { get; private set; }

    /// <summary>The design the customer chose from their fabric photo (T38), when the order started from one.</summary>
    public DesignSpec? DesignSpec { get; private set; }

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
    /// changes nothing. <paramref name="actorUserId"/> is null for System.
    /// </summary>
    public OrderRefusal? Apply(
        OrderStatus to, OrderActor actor, string? actorUserId, string? reason, DateTimeOffset now, DateOnly? completionDate = null)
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

        if (to == OrderStatus.Rework) RemakeCount++;
        if (to == OrderStatus.Delivered) DeliveredAtUtc = now;
        if (to is OrderStatus.ReadyForPickup or OrderStatus.Delivered or OrderStatus.Rework) LateSinceUtc = null;
        if (to == OrderStatus.Cancelled && actor == OrderActor.Customer && IsBeingMade(Status)) CancelledForLateTailor = true;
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
        Append(from, to, actor, actorUserId, trimmed, now);
        return null;
    }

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
        if (!IsBeingMade(Status) || CompletionDate is not { } current)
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
    /// being made and no extension request is waiting for the customer. Remakes are excluded because
    /// <see cref="CompletionDate"/> records the initial delivery deadline.
    /// </summary>
    public bool IsOverdue(DateTimeOffset now) =>
        RemakeCount == 0 && IsBeingMade(Status) && CompletionDate is { } date && Extension?.Status != ExtensionStatus.Pending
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

    private void Append(OrderStatus? from, OrderStatus to, OrderActor actor, string? actorUserId, string? reason, DateTimeOffset now)
    {
        LastSequence++;
        _events.Add(OrderEvent.Record(Id, LastSequence, from, to, actor, actorUserId, reason, now));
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
    public DateTimeOffset OccurredAtUtc { get; private set; }

    internal static OrderEvent Record(
        string orderId, int sequence, OrderStatus? from, OrderStatus to, OrderActor actor, string? actorUserId, string? reason,
        DateTimeOffset now) => new()
        {
            OrderId = orderId,
            Sequence = sequence,
            FromStatus = from,
            ToStatus = to,
            Actor = actor,
            ActorUserId = actorUserId,
            Reason = reason,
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
