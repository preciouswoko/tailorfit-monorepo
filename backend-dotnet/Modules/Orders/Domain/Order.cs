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

    private readonly List<OrderEvent> _events = [];
    private readonly List<OrderRider> _riders = [];

    private Order() { }

    public string Id { get; private set; } = $"ORD-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomerUserId { get; private set; } = string.Empty;
    public string TailorId { get; private set; } = string.Empty;
    public string TailorUserId { get; private set; } = string.Empty;
    public string? DesignId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public long PriceMinor { get; private set; }
    public string Currency { get; private set; } = "NGN";

    /// <summary>True when the customer's own fabric must be collected and taken to the tailor before work starts.</summary>
    public bool RequiresMaterialPickup { get; private set; }

    public OrderStatus Status { get; private set; }

    /// <summary>Where the order was when it was disputed, so an admin can resume it there.</summary>
    public OrderStatus? StatusBeforeDispute { get; private set; }

    /// <summary>The date the tailor promises the garment, set when the timeline is issued.</summary>
    public DateOnly? CompletionDate { get; private set; }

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

    /// <summary>Fit or style notes from the customer, for the tailor.</summary>
    public string? Notes { get; private set; }

    public OrderAddress? DeliveryAddress { get; private set; }

    /// <summary>Where a rider collects the customer's fabric; set only when <see cref="RequiresMaterialPickup"/>.</summary>
    public OrderAddress? MaterialPickupAddress { get; private set; }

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
            Title = placement.Title.Length > MaxTitleLength ? placement.Title[..MaxTitleLength] : placement.Title,
            PriceMinor = placement.PriceMinor,
            MeasurementSetId = placement.MeasurementSetId,
            MeasurementVersionId = placement.MeasurementVersionId,
            Notes = string.IsNullOrWhiteSpace(placement.Notes) ? null : placement.Notes.Trim(),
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
            && (placement.MaterialPickupAddress is not null || delivery.Express || placement.Charges.DeliveryExtrasMinor != 0))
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
        }

        var from = Status;
        if (to == OrderStatus.Disputed) StatusBeforeDispute = from;
        else if (from == OrderStatus.Disputed) StatusBeforeDispute = null;

        Status = to;
        UpdatedAtUtc = now;
        Append(from, to, actor, actorUserId, trimmed, now);
        return null;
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
