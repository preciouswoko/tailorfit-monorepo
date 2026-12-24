using TailorFit.BuildingBlocks.Domain;

namespace TailorFit.Modules.Dispatch.Domain;

/// <summary>
/// One rider trip for an order: the fabric run from the customer to the tailor, or the garment run back. It is offered
/// to one rider at a time for <see cref="OfferWindow"/>; the first rider to accept is assigned and their share of the
/// trip fee is locked then, so later pricing changes never alter what they were promised.
/// </summary>
public sealed class DeliveryLeg
{
    public static readonly TimeSpan OfferWindow = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan RetryAfter = TimeSpan.FromSeconds(30);

    /// <summary>A rider who declined or let an offer lapse isn't asked again for this trip until this long has passed.</summary>
    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(5);

    public const int MaxReasonLength = 500;

    /// <summary>Wrong handover codes allowed per code before it is replaced and handovers pause.</summary>
    public const int MaxHandoverAttempts = 5;

    /// <summary>How long handovers pause after <see cref="MaxHandoverAttempts"/> wrong codes.</summary>
    public static readonly TimeSpan HandoverLockout = TimeSpan.FromMinutes(15);

    private readonly List<LegOffer> _offers = [];
    private readonly List<LegHandover> _handovers = [];

    private DeliveryLeg() { }

    public string Id { get; private set; } = $"LEG-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;
    public LegKind Kind { get; private set; }
    public LegStatus Status { get; private set; }

    public double FromLatitude { get; private set; }
    public double FromLongitude { get; private set; }
    public string FromArea { get; private set; } = string.Empty;
    public double ToLatitude { get; private set; }
    public double ToLongitude { get; private set; }
    public string ToArea { get; private set; } = string.Empty;
    public long DistanceMeters { get; private set; }

    /// <summary>What the customer paid for this trip at checkout (kobo).</summary>
    public long FeeMinor { get; private set; }

    /// <summary>The rider's share of <see cref="FeeMinor"/> in basis points, from the order's pricing snapshot.</summary>
    public int RiderShareBps { get; private set; }

    public string Currency { get; private set; } = "NGN";

    public string? RiderId { get; private set; }
    public string? RiderUserId { get; private set; }

    /// <summary>The customer's optional preferred rider, offered first before falling back to nearest-online auto-dispatch.</summary>
    public string? PreferredRiderId { get; private set; }

    /// <summary>The rider's pay for this trip, fixed when they accept. Paid out when the trip is completed (T24).</summary>
    public long? RiderPayMinor { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? AssignedAtUtc { get; private set; }
    public DateTimeOffset? CompletedAtUtc { get; private set; }
    public DateTimeOffset? CancelledAtUtc { get; private set; }

    /// <summary>When a trip with no rider is searched again.</summary>
    public DateTimeOffset? NextSearchAtUtc { get; private set; }

    /// <summary>Searches that found nobody since the last offer; the first one tells the operations team.</summary>
    public int EmptySearches { get; private set; }

    /// <summary>
    /// The code the person handing the goods to the rider reads out at collection (T21). Never shown to the rider.
    /// </summary>
    public string PickupCode { get; private set; } = string.Empty;

    /// <summary>The code the person receiving the goods reads out to the rider. Never shown to the rider.</summary>
    public string DropoffCode { get; private set; } = string.Empty;

    public int PickupCodeFailures { get; private set; }
    public int DropoffCodeFailures { get; private set; }

    /// <summary>Set after too many wrong codes; no handover on this trip is accepted until then.</summary>
    public DateTimeOffset? HandoverLockedUntilUtc { get; private set; }

    /// <summary>When the rider collected the goods in the app.</summary>
    public DateTimeOffset? PickedUpAtUtc { get; private set; }

    /// <summary>When the rider handed the goods over in the app.</summary>
    public DateTimeOffset? DroppedOffAtUtc { get; private set; }

    /// <summary>
    /// The rider who still has the goods although the trip was given to someone else. The next rider must take the goods
    /// from them with <see cref="TransferCode"/> before going on, so there is never a gap in who held them.
    /// </summary>
    public string? GoodsWithRiderUserId { get; private set; }

    /// <summary>That rider's profile id, so the trip isn't offered straight back to them.</summary>
    public string? GoodsWithRiderId { get; private set; }

    /// <summary>The code the rider with the goods reads out to the new rider. Never shown to the new rider.</summary>
    public string? TransferCode { get; private set; }

    public int TransferCodeFailures { get; private set; }

    /// <summary>When admins were told this trip isn't moving, so they hear of it once per rider.</summary>
    public DateTimeOffset? StalledAlertAtUtc { get; private set; }

    /// <summary>How long a rider may take to collect, once assigned, before admins are told.</summary>
    public static readonly TimeSpan CollectWithin = TimeSpan.FromHours(2);

    /// <summary>How long a rider may carry the goods before admins are told.</summary>
    public static readonly TimeSpan DeliverWithin = TimeSpan.FromHours(6);

    /// <summary>
    /// True the first time the assigned rider has taken too long: to collect the goods, or to hand them over once on board.
    /// </summary>
    public bool RaiseStalled(DateTimeOffset now)
    {
        if (Status != LegStatus.Assigned || StalledAlertAtUtc is not null || DroppedOffAtUtc is not null) return false;
        var dueAt = PickedUpAtUtc is { } collected ? Later(collected, AssignedAtUtc) + DeliverWithin : AssignedAtUtc + CollectWithin;
        if (now < dueAt) return false;
        StalledAlertAtUtc = now;
        return true;
    }

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset? b) => b is { } other && other > a ? other : a;

    /// <summary>
    /// The order state a verified handover still has to move the order to (for example MaterialReceived). Cleared once
    /// the order has moved; <c>DispatchSweep</c> retries anything left, so a handover always reaches the order.
    /// </summary>
    public string? OrderMoveDue { get; private set; }

    /// <summary>
    /// The customer wasn't there to take the garment (T29), so the rider is taking it back to the tailor: the drop-off is
    /// now the tailor's workshop and the tailor reads out the drop-off code.
    /// </summary>
    public bool ReturningToTailor { get; private set; }

    /// <summary>Set when the trip ended because the customer wasn't there to hand over the goods (T29). The rider is still paid.</summary>
    public DateTimeOffset? CustomerUnavailableAtUtc { get; private set; }

    /// <summary>
    /// The trip after a missed handover waits for the customer to choose a time (T29): no rider is looked for until
    /// they do.
    /// </summary>
    public bool AwaitingCustomer { get; private set; }

    /// <summary>
    /// A trip the tailor is responsible for (T29): a fit remake's return and redelivery, or the fabric going home after
    /// the tailor was late. Its rider pay is charged to the tailor, unless the trip failed because the customer wasn't there.
    /// </summary>
    public bool ChargeTailor { get; private set; }

    /// <summary>True when the rider's pay for this trip is charged to the tailor (T29).</summary>
    public bool ChargedToTailor => ChargeTailor && CustomerUnavailableAtUtc is null;

    public IReadOnlyList<LegOffer> Offers => _offers;

    public IReadOnlyList<LegHandover> Handovers => _handovers;

    /// <summary>
    /// The customer deleted their account (T41b): both ends of the trip are rounded to about a kilometre and the
    /// handover pins are cleared, so the trip no longer shows where they live. Distances and fees stay as recorded.
    /// </summary>
    public void BlurLocations()
    {
        FromLatitude = Math.Round(FromLatitude, 2);
        FromLongitude = Math.Round(FromLongitude, 2);
        ToLatitude = Math.Round(ToLatitude, 2);
        ToLongitude = Math.Round(ToLongitude, 2);
        foreach (var handover in _handovers) handover.ClearLocation();
    }

    /// <summary>The handover the rider has to record next, or null when the trip has no rider or is finished.</summary>
    public HandoverStage? NextHandover => Status != LegStatus.Assigned ? null
        : PickedUpAtUtc is null ? HandoverStage.Pickup
        : GoodsWithRiderUserId is not null ? HandoverStage.Transfer
        : DroppedOffAtUtc is null ? HandoverStage.Dropoff
        : null;

    /// <summary>
    /// Who reads out the code for a stage: the fabric run goes customer to tailor, the garment run tailor to customer.
    /// </summary>
    public HandoverParty CodeHolder(HandoverStage stage) => (Kind, stage) switch
    {
        (_, HandoverStage.Transfer) => HandoverParty.Rider,
        (LegKind.MaterialPickup, HandoverStage.Pickup) => HandoverParty.Customer,
        (LegKind.MaterialPickup, HandoverStage.Dropoff) => HandoverParty.Tailor,
        (LegKind.Delivery, HandoverStage.Pickup) => HandoverParty.Tailor,
        (_, HandoverStage.Dropoff) when ReturningToTailor => HandoverParty.Tailor,
        // A garment going back for a remake: customer to tailor (T29).
        (LegKind.Return, HandoverStage.Pickup) => HandoverParty.Customer,
        (LegKind.Return, HandoverStage.Dropoff) => HandoverParty.Tailor,
        // The customer's fabric going home after a late tailor's order was cancelled: tailor to customer (T29).
        (LegKind.FabricReturn, HandoverStage.Pickup) => HandoverParty.Tailor,
        _ => HandoverParty.Customer
    };

    /// <summary>
    /// The rider is at the customer's stop now: collecting from them (fabric run, remake return) or delivering to them
    /// (garment run, fabric return). Only then can the rider report that the customer isn't there.
    /// </summary>
    public bool IsAtCustomerStop => NextHandover is { } next && CodeHolder(next) == HandoverParty.Customer;

    /// <summary>The code a party holds on this trip while that handover is still to come; null otherwise.</summary>
    public string? CodeFor(HandoverParty party)
    {
        if (!IsOpen) return null;
        if (PickedUpAtUtc is null && CodeHolder(HandoverStage.Pickup) == party) return PickupCode;
        if (DroppedOffAtUtc is null && CodeHolder(HandoverStage.Dropoff) == party) return DropoffCode;
        return null;
    }

    /// <summary>Where the rider is heading now: the pickup point until they collect, then the drop-off point.</summary>
    public (double Latitude, double Longitude) NextStop =>
        PickedUpAtUtc is null ? (FromLatitude, FromLongitude) : (ToLatitude, ToLongitude);

    /// <summary>
    /// The customer follows the rider on every trip they have. The tailor sees the rider's position only while the
    /// rider comes to collect a garment from them: at any other time the position would give away the customer's
    /// address, which tailors never see.
    /// </summary>
    public bool MaySeeRiderPosition(HandoverParty party) =>
        Status == LegStatus.Assigned
        && (party == HandoverParty.Customer || (CodeHolder(HandoverStage.Pickup) == HandoverParty.Tailor && PickedUpAtUtc is null));

    /// <summary>A party is told when the rider will reach them: the customer always, the tailor while the rider heads to them.</summary>
    public bool MaySeeArrivalTime(HandoverParty party) =>
        Status == LegStatus.Assigned
        && (party == HandoverParty.Customer || NextHandover is { } next && CodeHolder(next) == HandoverParty.Tailor);

    /// <summary>The storage folder an optional handover photo must be uploaded under, so a photo can't be borrowed from another trip.</summary>
    public string PhotoFolder(HandoverStage stage) => $"handovers/{Id}/{stage.ToString().ToLowerInvariant()}/";

    /// <summary>
    /// The rider records a handover with the code the other person read out, and optionally a photo of the goods
    /// already uploaded. A wrong code
    /// counts against that code; the last allowed miss replaces the code and pauses handovers for
    /// <see cref="HandoverLockout"/>, so 4 digits can't be guessed. When <paramref name="codeRequired"/> is false (a
    /// customer who turned their PIN off) nothing more is needed and any code sent is ignored.
    /// </summary>
    public HandoverOutcome RecordHandover(
        HandoverStage stage, string riderUserId, string? code, string? photoObjectKey, double? latitude, double? longitude, DateTimeOffset now,
        bool codeRequired = true)
    {
        if (RiderUserId != riderUserId) return new(HandoverResult.NotYourTrip);
        if (Status != LegStatus.Assigned) return new(HandoverResult.NotActive);
        if (NextHandover != stage) return new(HandoverResult.OutOfOrder);
        if (codeRequired && HandoverLockedUntilUtc > now) return new(HandoverResult.Locked, 0, HandoverLockedUntilUtc);
        if (photoObjectKey is not null && !photoObjectKey.StartsWith(PhotoFolder(stage), StringComparison.Ordinal))
            throw new ArgumentException("The photo doesn't belong to this handover.", nameof(photoObjectKey));

        if (codeRequired && !HandoverCode.Matches(ExpectedCode(stage), code))
        {
            UpdatedAtUtc = now;
            var failures = CountFailure(stage);
            if (failures < MaxHandoverAttempts) return new(HandoverResult.WrongCode, MaxHandoverAttempts - failures);

            ReplaceCode(stage);
            HandoverLockedUntilUtc = now + HandoverLockout;
            return new(HandoverResult.Locked, 0, HandoverLockedUntilUtc) { CodeReplaced = true };
        }

        _handovers.Add(LegHandover.Record(Id, stage, riderUserId, photoObjectKey, latitude, longitude, now,
            stage == HandoverStage.Transfer ? GoodsWithRiderUserId : null));
        switch (stage)
        {
            case HandoverStage.Pickup:
                PickedUpAtUtc = now;
                PickupCodeFailures = 0;
                break;
            case HandoverStage.Transfer:
                EndTransfer();
                break;
            default:
                DroppedOffAtUtc = now;
                DropoffCodeFailures = 0;
                break;
        }
        UpdatedAtUtc = now;
        return new(HandoverResult.Verified);
    }

    /// <summary>Remembers that the order still has to move after a verified handover.</summary>
    public void ExpectOrderMove(string toStatus) => OrderMoveDue = toStatus;

    /// <summary>The order has moved (or no longer can); nothing is left to repair.</summary>
    public void OrderMoveDone() => OrderMoveDue = null;

    private string ExpectedCode(HandoverStage stage) => stage switch
    {
        HandoverStage.Pickup => PickupCode,
        HandoverStage.Transfer => TransferCode ?? string.Empty,
        _ => DropoffCode
    };

    private int CountFailure(HandoverStage stage) => stage switch
    {
        HandoverStage.Pickup => ++PickupCodeFailures,
        HandoverStage.Transfer => ++TransferCodeFailures,
        _ => ++DropoffCodeFailures
    };

    private void ReplaceCode(HandoverStage stage)
    {
        switch (stage)
        {
            case HandoverStage.Pickup:
                PickupCode = HandoverCode.NewUnlike(DropoffCode);
                PickupCodeFailures = 0;
                break;
            case HandoverStage.Transfer:
                TransferCode = HandoverCode.NewUnlike(DropoffCode);
                TransferCodeFailures = 0;
                break;
            default:
                DropoffCode = HandoverCode.NewUnlike(PickupCode);
                DropoffCodeFailures = 0;
                break;
        }
    }

    private void EndTransfer()
    {
        GoodsWithRiderUserId = null;
        GoodsWithRiderId = null;
        TransferCode = null;
        TransferCodeFailures = 0;
    }

    public LegOffer? PendingOffer => _offers.FirstOrDefault(o => o.Status == OfferStatus.Pending);

    public bool IsOpen => Status is LegStatus.Searching or LegStatus.Offered or LegStatus.Assigned;

    /// <summary>What the rider earns if they take the trip now: <see cref="FeeMinor"/> × share, rounded half away from zero.</summary>
    public long ExpectedRiderPayMinor =>
        (long)Math.Round(FeeMinor * (decimal)RiderShareBps / 10_000m, MidpointRounding.AwayFromZero);

    /// <param name="awaitingCustomer">The last trip of this kind failed because the customer wasn't there: wait for them to choose a time (T29).</param>
    public static DeliveryLeg Plan(LegPlan plan, DateTimeOffset now, bool awaitingCustomer = false)
    {
        if (plan.FeeMinor < 0) throw new ArgumentOutOfRangeException(nameof(plan), "A trip fee can't be negative.");
        if (plan.RiderShareBps is < 0 or > 10_000) throw new ArgumentOutOfRangeException(nameof(plan), "The rider share must be 0 to 10,000 bps.");

        var pickupCode = HandoverCode.New();
        return new DeliveryLeg
        {
            PickupCode = pickupCode,
            DropoffCode = HandoverCode.NewUnlike(pickupCode),
            OrderId = plan.OrderId,
            Kind = plan.Kind,
            Status = LegStatus.Searching,
            FromLatitude = plan.FromLatitude,
            FromLongitude = plan.FromLongitude,
            FromArea = Trim(plan.FromArea),
            ToLatitude = plan.ToLatitude,
            ToLongitude = plan.ToLongitude,
            ToArea = Trim(plan.ToArea),
            DistanceMeters = plan.DistanceMeters,
            FeeMinor = plan.FeeMinor,
            RiderShareBps = plan.RiderShareBps,
            Currency = plan.Currency,
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            ChargeTailor = plan.ChargeTailor,
            PreferredRiderId = string.IsNullOrWhiteSpace(plan.PreferredRiderId) ? null : plan.PreferredRiderId.Trim(),
            AwaitingCustomer = awaitingCustomer,
            NextSearchAtUtc = awaitingCustomer ? null : now
        };
    }

    /// <summary>Longest a customer may push a trip back when choosing a new time.</summary>
    public static readonly TimeSpan MaxRescheduleAhead = TimeSpan.FromDays(14);

    /// <summary>
    /// The customer chose when the rider should come after a missed handover (T29). The search for a rider starts then.
    /// Returns false when the trip isn't waiting for them.
    /// </summary>
    public bool Reschedule(DateTimeOffset startAt, DateTimeOffset now)
    {
        if (Status != LegStatus.Searching || !AwaitingCustomer) return false;
        AwaitingCustomer = false;
        NextSearchAtUtc = startAt > now ? startAt : now;
        UpdatedAtUtc = now;
        return true;
    }

    /// <summary>
    /// Riders not to ask now: anyone with a live offer, anyone taken off this trip by an admin, and anyone who declined
    /// or let an offer lapse recently.
    /// </summary>
    public IReadOnlySet<string> RidersNotToAsk(DateTimeOffset now) => _offers
        .Where(o => o.Status is OfferStatus.Pending or OfferStatus.Accepted
            || (o.RespondedAtUtc ?? o.ExpiresAtUtc) > now - AskAgainAfter)
        .Select(o => o.RiderId)
        .Concat(GoodsWithRiderId is { } holder ? [holder] : Array.Empty<string>())
        .ToHashSet();

    public bool IsDueForSearch(DateTimeOffset now) =>
        Status == LegStatus.Searching && !AwaitingCustomer && (NextSearchAtUtc is null || NextSearchAtUtc <= now);

    /// <summary>
    /// True when the trip is actively searching for or offered to a rider right now, excluding trips waiting for the
    /// customer to pick a time or scheduled for a future time after a reschedule.
    /// </summary>
    public bool IsActivelyUnassigned(DateTimeOffset now) =>
        Status == LegStatus.Offered
        || (Status == LegStatus.Searching
            && !AwaitingCustomer
            && (EmptySearches > 0 || NextSearchAtUtc is null || NextSearchAtUtc <= now));

    /// <summary>
    /// When the current rider-search round started for <paramref name="acceptedOfferId"/>: the earliest offer made after
    /// any previous withdrawn/reassigned round, so reschedules and admin reassignments don't inflate assignment latency.
    /// </summary>
    public DateTimeOffset SearchStartedAtForOffer(string acceptedOfferId, DateTimeOffset fallback)
    {
        var ordered = _offers.OrderBy(o => o.OfferedAtUtc).ToList();
        var acceptedIndex = ordered.FindIndex(o => o.Id == acceptedOfferId);
        if (acceptedIndex < 0) return fallback;

        var roundStart = 0;
        for (var i = acceptedIndex - 1; i >= 0; i--)
        {
            if (ordered[i].Status is OfferStatus.Withdrawn or OfferStatus.Accepted)
            {
                roundStart = i + 1;
                break;
            }
        }
        return ordered[roundStart].OfferedAtUtc;
    }

    public LegOffer Offer(string riderId, string riderUserId, DateTimeOffset now)
    {
        if (Status != LegStatus.Searching) throw new InvalidOperationException($"Only a trip still looking for a rider can be offered, not {Status}.");

        var offer = LegOffer.Create(Id, riderId, riderUserId, now, now + OfferWindow);
        _offers.Add(offer);
        Status = LegStatus.Offered;
        NextSearchAtUtc = null;
        EmptySearches = 0;
        UpdatedAtUtc = now;
        return offer;
    }

    /// <summary>Nobody suitable is nearby: look again after <see cref="RetryAfter"/>. True the first time, to raise it once.</summary>
    public bool NoRiderFound(DateTimeOffset now)
    {
        if (Status != LegStatus.Searching) throw new InvalidOperationException($"This trip isn't searching; it is {Status}.");

        EmptySearches++;
        NextSearchAtUtc = now + RetryAfter;
        UpdatedAtUtc = now;
        return EmptySearches == 1;
    }

    public LegRefusal? Accept(string offerId, string riderUserId, DateTimeOffset now)
    {
        var offer = _offers.FirstOrDefault(o => o.Id == offerId && o.RiderUserId == riderUserId);
        if (offer is null) return LegRefusal.NotFound;
        if (offer.Status != OfferStatus.Pending || Status != LegStatus.Offered) return LegRefusal.NoLongerOpen;
        if (now > offer.ExpiresAtUtc)
        {
            ExpirePendingOffer(now);
            return LegRefusal.NoLongerOpen;
        }

        offer.Respond(OfferStatus.Accepted, now);
        AssignTo(offer.RiderId, offer.RiderUserId, now);
        return null;
    }

    public LegRefusal? Decline(string offerId, string riderUserId, DateTimeOffset now)
    {
        var offer = _offers.FirstOrDefault(o => o.Id == offerId && o.RiderUserId == riderUserId);
        if (offer is null) return LegRefusal.NotFound;
        if (offer.Status != OfferStatus.Pending) return LegRefusal.NoLongerOpen;

        offer.Respond(OfferStatus.Declined, now);
        BackToSearching(now);
        return null;
    }

    /// <summary>Ends an offer that ran out of time; true when there was one.</summary>
    public bool ExpirePendingOffer(DateTimeOffset now)
    {
        if (PendingOffer is not { } offer || now <= offer.ExpiresAtUtc) return false;

        offer.Respond(OfferStatus.Expired, now);
        BackToSearching(now);
        return true;
    }

    /// <summary>
    /// An admin takes the trip off its rider (or withdraws a live offer) and either names the next rider or lets dispatch
    /// search again. Returns the rider user id who lost the trip, if any. When the goods are already on board they stay with
    /// that rider until the next one takes them with a code, unless <paramref name="goodsAlreadyPassed"/>: the admin
    /// knows the named rider has them (for example the first rider's phone is broken).
    /// </summary>
    public string? Reassign(string? riderId, string? riderUserId, DateTimeOffset now, bool goodsAlreadyPassed = false)
    {
        if (!IsOpen) throw new InvalidOperationException($"A {Status} trip can't be reassigned.");
        if (DroppedOffAtUtc is not null) throw new InvalidOperationException("A trip whose drop-off is already recorded can't be reassigned.");
        if ((riderId is null) != (riderUserId is null)) throw new ArgumentException("Give both the rider id and user id, or neither.");

        if (goodsAlreadyPassed && (riderId is null || PickedUpAtUtc is null))
            throw new ArgumentException("Goods can only have been passed to a named rider, after they were collected.", nameof(goodsAlreadyPassed));

        var previous = RiderUserId;
        PendingOffer?.Respond(OfferStatus.Withdrawn, now);
        TrackGoods(riderUserId, goodsAlreadyPassed, now);
        RiderId = null;
        RiderUserId = null;
        RiderPayMinor = null;
        AssignedAtUtc = null;

        if (riderId is null) BackToSearching(now);
        else AssignTo(riderId, riderUserId!, now);
        return previous;
    }

    /// <summary>Keeps who has the goods right when the trip changes rider after the pickup.</summary>
    private void TrackGoods(string? nextRiderUserId, bool alreadyPassed, DateTimeOffset now)
    {
        if (PickedUpAtUtc is null) return;
        // Still waiting for an earlier transfer: the goods never left that rider.
        var holderUserId = GoodsWithRiderUserId ?? RiderUserId;
        var holderId = GoodsWithRiderId ?? RiderId;
        if (holderUserId is null) return;

        if (holderUserId == nextRiderUserId)
        {
            EndTransfer();
            return;
        }
        if (alreadyPassed)
        {
            _handovers.Add(LegHandover.Record(Id, HandoverStage.Transfer, nextRiderUserId!, null, null, null, now, holderUserId));
            EndTransfer();
            return;
        }
        if (GoodsWithRiderUserId is not null) return;
        GoodsWithRiderUserId = holderUserId;
        GoodsWithRiderId = holderId;
        ReplaceCode(HandoverStage.Transfer);
        HandoverLockedUntilUtc = null;
    }

    public void Complete(DateTimeOffset now)
    {
        if (Status == LegStatus.Completed) return;
        if (Status != LegStatus.Assigned) throw new InvalidOperationException($"Only an assigned trip can be completed, not {Status}.");

        Status = LegStatus.Completed;
        CompletedAtUtc = now;
        NextSearchAtUtc = null;
        UpdatedAtUtc = now;
    }

    /// <summary>
    /// The rider is at the customer's door and nobody is there (T29). Before collecting anything the trip simply ends:
    /// it counts as done, so the rider is paid for the journey, and a new trip waits for the customer to pick a time.
    /// With the garment already on board the rider takes it back to the tailor instead, who holds it until then.
    /// Returns false when the rider isn't at the customer's stop.
    /// </summary>
    public bool CustomerUnavailable(DateTimeOffset now)
    {
        if (Status != LegStatus.Assigned || !IsAtCustomerStop) return false;

        CustomerUnavailableAtUtc = now;
        UpdatedAtUtc = now;
        if (NextHandover == HandoverStage.Pickup)
        {
            Status = LegStatus.Completed;
            CompletedAtUtc = now;
            NextSearchAtUtc = null;
            return true;
        }

        // Garment run with the garment on board: back to the tailor's workshop.
        // Rotate the drop-off code and clear any prior door lockout so the customer's previously visible code cannot be reused.
        ReturningToTailor = true;
        ToLatitude = FromLatitude;
        ToLongitude = FromLongitude;
        ToArea = FromArea;
        var previousDropoff = DropoffCode;
        do { DropoffCode = HandoverCode.NewUnlike(PickupCode); } while (DropoffCode == previousDropoff);
        DropoffCodeFailures = 0;
        HandoverLockedUntilUtc = null;
        return true;
    }

    public void Cancel(DateTimeOffset now)
    {
        if (!IsOpen) return;

        PendingOffer?.Respond(OfferStatus.Withdrawn, now);
        Status = LegStatus.Cancelled;
        CancelledAtUtc = now;
        NextSearchAtUtc = null;
        UpdatedAtUtc = now;
    }

    private void AssignTo(string riderId, string riderUserId, DateTimeOffset now)
    {
        RiderId = riderId;
        RiderUserId = riderUserId;
        RiderPayMinor = ExpectedRiderPayMinor;
        Status = LegStatus.Assigned;
        StalledAlertAtUtc = null;
        AssignedAtUtc = now;
        NextSearchAtUtc = null;
        EmptySearches = 0;
        UpdatedAtUtc = now;
    }

    private void BackToSearching(DateTimeOffset now)
    {
        Status = LegStatus.Searching;
        NextSearchAtUtc = now;
        UpdatedAtUtc = now;
    }

    private static string Trim(string? area)
    {
        var value = (area ?? string.Empty).Trim();
        return value.Length > 100 ? value[..100] : value;
    }
}

/// <summary>Everything needed to plan a trip, taken from the order's checkout snapshot.</summary>
public sealed record LegPlan(
    string OrderId, LegKind Kind,
    double FromLatitude, double FromLongitude, string FromArea,
    double ToLatitude, double ToLongitude, string ToArea,
    long DistanceMeters, long FeeMinor, int RiderShareBps, string Currency, bool ChargeTailor = false, string? PreferredRiderId = null);

/// <summary>One rider asked to take a trip. A trip has at most one pending offer at a time.</summary>
public sealed class LegOffer
{
    private LegOffer() { }

    public string Id { get; private set; } = $"OFR-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string LegId { get; private set; } = string.Empty;
    public string RiderId { get; private set; } = string.Empty;
    public string RiderUserId { get; private set; } = string.Empty;
    public OfferStatus Status { get; private set; }
    public DateTimeOffset OfferedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }
    public DateTimeOffset? RespondedAtUtc { get; private set; }

    internal static LegOffer Create(string legId, string riderId, string riderUserId, DateTimeOffset now, DateTimeOffset expiresAt) =>
        new()
        {
            LegId = legId,
            RiderId = riderId,
            RiderUserId = riderUserId,
            Status = OfferStatus.Pending,
            OfferedAtUtc = now,
            ExpiresAtUtc = expiresAt
        };

    internal void Respond(OfferStatus status, DateTimeOffset now)
    {
        Status = status;
        RespondedAtUtc = now;
    }
}

public enum LegKind
{
    /// <summary>Customer's fabric to the tailor.</summary>
    MaterialPickup,

    /// <summary>Finished garment from the tailor to the customer.</summary>
    Delivery,

    /// <summary>The garment back from the customer to the tailor for a remake (T29).</summary>
    Return,

    /// <summary>The customer's fabric back from the tailor after their order was cancelled (T29).</summary>
    FabricReturn
}

public enum LegStatus
{
    Searching,
    Offered,
    Assigned,
    Completed,
    Cancelled
}

public enum OfferStatus
{
    Pending,
    Accepted,
    Declined,
    Expired,
    Withdrawn
}

public enum LegRefusal
{
    /// <summary>No such offer for this rider.</summary>
    NotFound,

    /// <summary>The offer was already answered, ran out of time, or was withdrawn.</summary>
    NoLongerOpen
}
