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
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    /// <summary>Number of events so far; each event's sequence is unique per order.</summary>
    public int LastSequence { get; private set; }

    public IReadOnlyList<OrderEvent> Events => _events;
    public IReadOnlyList<OrderRider> Riders => _riders;

    public static Order Place(
        string customerUserId, string tailorId, string tailorUserId, string? designId, string title, long priceMinor,
        bool requiresMaterialPickup, DateTimeOffset now)
    {
        var order = new Order
        {
            CustomerUserId = customerUserId,
            TailorId = tailorId,
            TailorUserId = tailorUserId,
            DesignId = designId,
            Title = title.Length > MaxTitleLength ? title[..MaxTitleLength] : title,
            PriceMinor = priceMinor,
            RequiresMaterialPickup = requiresMaterialPickup,
            Status = OrderStatus.Placed,
            PlacedAtUtc = now,
            UpdatedAtUtc = now
        };
        order.Append(null, OrderStatus.Placed, OrderActor.Customer, customerUserId, null, now);
        return order;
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
