using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// Finds the nearest rider who may take a trip right now: online in the location index and in the rider directory,
/// verified, past due diligence (a verified guarantor), not blacklisted, and not already busy with another offer or trip.
/// Checks run every time, so a rider blacklisted while online is never offered work.
/// </summary>
public sealed class RiderMatcher(
    IRiderLocations locations,
    IRiderDirectory riders,
    IDueDiligence dueDiligence,
    IUserDirectory users,
    IBlacklist blacklist,
    IDeliveryLegRepository legs,
    TimeProvider clock)
{
    public const double SearchRadiusKm = 15;
    private const int Candidates = 20;

    /// <summary>
    /// The rider to offer this trip to, or null when nobody suitable is nearby (or locations are down).
    /// When the customer chose a preferred rider, try that rider first; if offline, too far from the pickup,
    /// busy, ineligible, or already asked (declined or expired), fall back seamlessly to nearest-online auto-dispatch.
    /// </summary>
    public async Task<RiderReference?> FindAsync(DeliveryLeg leg, IReadOnlySet<string> skip, CancellationToken ct = default)
    {
        if (leg.PreferredRiderId is { } preferredId && !skip.Contains(preferredId))
        {
            var busyPreferred = await legs.BusyRiderIdsAsync([preferredId], ct);
            if (!busyPreferred.Contains(preferredId) && await IsNearPickupAsync(preferredId, leg, ct))
            {
                var preferred = await MayTakeWorkAsync(preferredId, ct);
                if (preferred is not null) return preferred;
            }
        }

        if (!locations.IsAvailable) return null;

        IReadOnlyList<NearbyRider> nearby;
        try
        {
            nearby = await locations.NearestOnlineAsync(leg.FromLatitude, leg.FromLongitude, SearchRadiusKm, Candidates, ct);
        }
        catch (RiderLocationUnavailableException)
        {
            return null;
        }

        var candidates = nearby.Where(r => !skip.Contains(r.RiderId)).ToList();
        if (candidates.Count == 0) return null;

        var busy = await legs.BusyRiderIdsAsync(candidates.Select(c => c.RiderId).ToList(), ct);
        foreach (var candidate in candidates.Where(c => !busy.Contains(c.RiderId)))
        {
            var rider = await MayTakeWorkAsync(candidate.RiderId, ct);
            if (rider is not null) return rider;
        }

        return null;
    }

    // The tailor can be in another city than the customer, so being in the delivery city is not enough for every trip.
    private async Task<bool> IsNearPickupAsync(string riderId, DeliveryLeg leg, CancellationToken ct) =>
        await riders.FindPositionAsync(riderId, ct) is { } position
        && GeoDistance.DistanceKm(position.Latitude, position.Longitude, leg.FromLatitude, leg.FromLongitude) <= SearchRadiusKm;

    /// <summary>The rider when they are verified, online, past due diligence and not blacklisted; otherwise null.</summary>
    public async Task<RiderReference?> MayTakeWorkAsync(string riderId, CancellationToken ct = default)
    {
        var rider = await riders.FindAsync(riderId, ct);
        if (rider is not { IsVerified: true, IsOnline: true }) return null;
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        if (rider.LicenceExpiry is { } expiry && expiry < today) return null;
        if (!await dueDiligence.CanRiderGoOnlineAsync(rider.UserId, ct)) return null;

        var contact = await users.GetContactAsync(rider.UserId, ct);
        if (contact is null || await blacklist.IsBlacklistedAsync(new BlacklistCheck(contact.Email, contact.PhoneNumber), ct)) return null;
        return rider;
    }
}

/// <summary>Offers a trip to the next suitable rider, or schedules another search and tells operations once.</summary>
public sealed class LegDispatcher(
    IDeliveryLegRepository legs,
    RiderMatcher matcher,
    INotificationPublisher notifications)
{
    /// <summary>True when an offer went out. The trip must be Searching and tracked.</summary>
    public async Task<bool> TryOfferAsync(DeliveryLeg leg, DateTimeOffset now, IReadOnlySet<string>? alsoSkip = null, CancellationToken ct = default)
    {
        if (!leg.IsDueForSearch(now)) return false;

        var skip = leg.RidersNotToAsk(now);
        if (alsoSkip is not null) skip = skip.Union(alsoSkip).ToHashSet();

        var rider = await matcher.FindAsync(leg, skip, ct);
        if (rider is null)
        {
            var firstMiss = leg.NoRiderFound(now);
            if (!await legs.TrySaveChangesAsync(ct)) return false;
            if (firstMiss)
            {
                await notifications.NotifyRoleAsync("Admin", "No rider nearby",
                    $"We couldn't find a free rider for the {Describe(leg.Kind)} on order {leg.OrderId} ({leg.FromArea}). " +
                    "We'll keep looking every 30 seconds, and you can assign a rider from the dispatch screen.",
                    link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
            }
            return false;
        }

        leg.Offer(rider.RiderId, rider.UserId, now);
        if (!await legs.TrySaveChangesAsync(ct)) return false;

        var preferredPrefix = string.Equals(rider.RiderId, leg.PreferredRiderId, StringComparison.Ordinal)
            ? "A customer requested you! "
            : string.Empty;
        await notifications.NotifyUserAsync(rider.UserId, "Rider", "New delivery job",
            $"{preferredPrefix}{Capitalise(Describe(leg.Kind))} from {leg.FromArea} to {leg.ToArea}, about {Money.Km(leg.DistanceMeters)}. " +
            $"You'll earn {Money.Naira(leg.ExpectedRiderPayMinor)}. Tap to accept within {(int)DeliveryLeg.OfferWindow.TotalSeconds} seconds.",
            link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
        return true;
    }

    internal static string Describe(LegKind kind) => kind switch
    {
        LegKind.MaterialPickup => "fabric pickup",
        LegKind.Return => "garment return for a remake",
        LegKind.FabricReturn => "fabric return to the customer",
        _ => "garment delivery"
    };

    private static string Capitalise(string text) => char.ToUpperInvariant(text[0]) + text[1..];
}

/// <summary>Creates an order's trips from its checkout snapshot. Planning the same trip twice does nothing.</summary>
public sealed class LegPlanner(IDeliveryLegRepository legs, LegDispatcher dispatcher, TimeProvider clock, ILogger<LegPlanner> logger)
{
    /// <summary>Plans the trip if it doesn't exist yet and offers it straight away.</summary>
    public async Task EnsureAsync(OrderDispatchInfo order, LegKind kind, CancellationToken ct = default)
    {
        var existing = await legs.ListForOrderAsync(order.OrderId, ct);
        if (existing.Any(l => l.Kind == kind && l.IsOpen)) return;
        // After a missed handover the next trip waits for the customer to choose a time (T29).
        var last = existing.Where(l => l.Kind == kind).MaxBy(l => l.CreatedAtUtc);
        var awaitingCustomer = last?.CustomerUnavailableAtUtc is not null;

        var plan = Plan(order, kind);
        if (plan is null)
        {
            logger.LogWarning("Order {OrderId} has no map pins for its {Kind} trip; it can't be dispatched.", order.OrderId, kind);
            return;
        }

        var now = clock.GetUtcNow();
        var leg = DeliveryLeg.Plan(plan, now, awaitingCustomer);
        legs.Add(leg);
        // Another request may have planned it at the same moment; the unique index keeps one.
        if (!await legs.TrySaveChangesAsync(ct)) return;
        if (!awaitingCustomer) await dispatcher.TryOfferAsync(leg, now, ct: ct);
    }

    /// <summary>
    /// Where each kind of trip goes and what it pays, from the checkout snapshot. Return trips reuse the fee of the trip
    /// they reverse.
    /// </summary>
    private static LegPlan? Plan(OrderDispatchInfo o, LegKind kind)
    {
        var (from, to, meters, fee) = kind switch
        {
            LegKind.MaterialPickup => (o.FabricPickup, o.Tailor, o.PickupDistanceMeters, o.PickupRiderBasisMinor),
            LegKind.FabricReturn => (o.Tailor, o.FabricPickup, o.PickupDistanceMeters, o.PickupRiderBasisMinor),
            LegKind.Return => (o.Customer, o.Tailor, o.DeliveryDistanceMeters, o.DeliveryRiderBasisMinor),
            _ => (o.Tailor, o.Customer, o.DeliveryDistanceMeters, o.DeliveryRiderBasisMinor)
        };
        if (from is null || to is null) return null;

        // The tailor is responsible for these trips: a remake's return and redelivery, and bringing the fabric home after
        // the tailor was late (the only way a cancelled order still has its fabric at the tailor).
        var chargeTailor = kind is LegKind.Return or LegKind.FabricReturn || (kind == LegKind.Delivery && o.RemakeCount > 0);
        return new LegPlan(o.OrderId, kind, from.Latitude, from.Longitude, from.Area, to.Latitude, to.Longitude, to.Area,
            meters, fee, o.RiderShareBps, o.Currency, chargeTailor, o.PreferredRiderId);
    }
}

/// <summary>
/// Reacts to order changes: payment for an order with fabric to collect plans the fabric run and moves the order to
/// MaterialPickup; ReadyForPickup plans the garment run; the tailor receiving the fabric or the garment being delivered
/// completes the trip; cancelling the order cancels its open trips. <see cref="DispatchSweep"/> repairs anything missed.
/// </summary>
public sealed class OrderDispatchListener(
    IOrderWorkflow orders,
    IDeliveryLegRepository legs,
    LegPlanner planner,
    TripCompletedPublisher completed,
    TimeProvider clock) : IOrderStatusChangedHandler
{
    public async Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default)
    {
        switch (change.ToStatus)
        {
            case "Paid":
            case "MaterialPickup":
            case "ReadyForPickup":
            case "OutForDelivery":
                await PlanAsync(change.OrderId, ct);
                break;
            case "MaterialReceived":
                await FinishAsync(change.OrderId, LegKind.MaterialPickup, ct);
                break;
            case "Delivered":
                await FinishAsync(change.OrderId, LegKind.Delivery, ct);
                break;
            case "Completed":
                await CloseOpenLegsAsync(change.OrderId, ct);
                break;
            case "Rework":
                // The garment goes back to the tailor for the remake (T29).
                await CloseOpenLegsAsync(change.OrderId, ct, keep: LegKind.Return);
                await PlanAsync(change.OrderId, ct);
                break;
            case "Sewing":
                await FinishAsync(change.OrderId, LegKind.Return, ct);
                // Sent back because it wasn't really finished: no rider should come for it yet.
                await CancelUncollectedDeliveryAsync(change.OrderId, ct);
                break;
            case "Cancelled":
                await CancelAllAsync(change.OrderId, ct);
                await ReturnFabricAsync(change.OrderId, ct);
                break;
        }
    }

    /// <summary>
    /// A cancelled order whose fabric a rider already took to the tailor (only possible when the tailor was late, T29):
    /// a rider brings the fabric back to the customer.
    /// </summary>
    public async Task ReturnFabricAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForDispatchAsync(orderId, ct);
        if (order is not { Status: "Cancelled", IsRiderDelivery: true, RequiresMaterialPickup: true }) return;

        var all = await legs.ListForOrderAsync(orderId, ct);
        var fabricAtTailor = all.Any(l => l.Kind == LegKind.MaterialPickup && l.DroppedOffAtUtc is not null);
        var alreadyHome = all.Any(l => l.Kind == LegKind.FabricReturn && l.Status == LegStatus.Completed && !l.ReturningToTailor);
        if (order.FabricReturnClosed || alreadyHome) return;
        // An admin may have recorded the fabric reaching the tailor by hand, so the order is asked too.
        if (fabricAtTailor || order.FabricToReturn) await planner.EnsureAsync(order, LegKind.FabricReturn, ct);
    }

    /// <summary>Reconciles any open legs whose order has moved past the leg's stage or ended.</summary>
    public async Task ReconcileOrderAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForDispatchAsync(orderId, ct);
        if (order is null) return;
        switch (order.Status)
        {
            case "Cancelled":
                await CancelAllAsync(orderId, ct);
                if (order.FabricReturnClosed) await CancelUncollectedAsync(orderId, LegKind.FabricReturn, ct);
                break;
            case "Completed":
                await CloseOpenLegsAsync(orderId, ct);
                break;
            case "Rework":
                await CloseOpenLegsAsync(orderId, ct, keep: LegKind.Return);
                break;
            case "Delivered":
                await FinishAsync(orderId, LegKind.MaterialPickup, ct);
                await FinishAsync(orderId, LegKind.Delivery, ct);
                break;
            case "MaterialReceived":
            case "TimelineIssued":
            case "Cutting":
            case "Sewing":
            case "FittingQC":
            case "ReadyForPickup":
            case "OutForDelivery":
                await FinishAsync(orderId, LegKind.MaterialPickup, ct);
                await FinishAsync(orderId, LegKind.Return, ct);
                break;
        }
    }

    /// <summary>Makes sure the trip the order is waiting for exists. Safe to call again and again.</summary>
    public async Task PlanAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForDispatchAsync(orderId, ct);
        if (order is not { IsRiderDelivery: true }) return;

        switch (order.Status)
        {
            case "Paid" when order.RequiresMaterialPickup:
                await planner.EnsureAsync(order, LegKind.MaterialPickup, ct);
                await orders.ApplySystemTransitionAsync(orderId, "MaterialPickup", ct: ct);
                break;
            case "MaterialPickup":
                await planner.EnsureAsync(order, LegKind.MaterialPickup, ct);
                break;
            case "ReadyForPickup":
            case "OutForDelivery":
                await planner.EnsureAsync(order, LegKind.Delivery, ct);
                break;
            case "Rework":
                await planner.EnsureAsync(order, LegKind.Return, ct);
                break;
        }
    }

    /// <summary>Completes the assigned trip. A trip nobody took (the fabric came another way) is cancelled instead.</summary>
    private async Task FinishAsync(string orderId, LegKind kind, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var finished = new List<DeliveryLeg>();
        foreach (var leg in (await legs.ListForOrderAsync(orderId, ct)).Where(l => l.Kind == kind && l.IsOpen))
        {
            if (leg.Status == LegStatus.Assigned)
            {
                leg.Complete(now);
                finished.Add(leg);
            }
            else leg.Cancel(now);
        }
        if (!await legs.TrySaveChangesAsync(ct)) return;
        foreach (var leg in finished) await completed.PublishAsync(leg, ct);
    }

    /// <summary>Closes any open legs on Completed/Rework: dropped-off assigned legs complete (and pay the rider), others cancel.</summary>
    private async Task CloseOpenLegsAsync(string orderId, CancellationToken ct, LegKind? keep = null)
    {
        var now = clock.GetUtcNow();
        var open = (await legs.ListForOrderAsync(orderId, ct)).Where(l => l.IsOpen && l.Kind != keep).ToList();
        if (open.Count == 0) return;

        var finished = new List<DeliveryLeg>();
        foreach (var leg in open)
        {
            if (leg.Status == LegStatus.Assigned && leg.DroppedOffAtUtc is not null)
            {
                leg.Complete(now);
                finished.Add(leg);
            }
            else
            {
                leg.Cancel(now);
            }
        }
        if (!await legs.TrySaveChangesAsync(ct)) return;
        foreach (var leg in finished) await completed.PublishAsync(leg, ct);
    }

    private Task CancelUncollectedDeliveryAsync(string orderId, CancellationToken ct) => CancelUncollectedAsync(orderId, LegKind.Delivery, ct);

    /// <summary>Cancels an open trip of this kind that nobody has collected anything on yet.</summary>
    private async Task CancelUncollectedAsync(string orderId, LegKind kind, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var waiting = (await legs.ListForOrderAsync(orderId, ct)).Where(l => l.Kind == kind && l.IsOpen && l.PickedUpAtUtc is null).ToList();
        if (waiting.Count == 0) return;
        foreach (var leg in waiting) leg.Cancel(now);
        await legs.TrySaveChangesAsync(ct);
    }

    /// <summary>Cancels every open trip except one bringing the customer's fabric home, which a cancellation starts.</summary>
    private async Task CancelAllAsync(string orderId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        foreach (var leg in (await legs.ListForOrderAsync(orderId, ct)).Where(l => l.Kind != LegKind.FabricReturn)) leg.Cancel(now);
        await legs.TrySaveChangesAsync(ct);
    }
}

/// <summary>Tells other modules (payments) that a rider finished a trip. A failing handler never undoes the trip.</summary>
public sealed class TripCompletedPublisher(IServiceProvider services, ILogger<TripCompletedPublisher> logger)
{
    public async Task PublishAsync(DeliveryLeg leg, CancellationToken ct = default)
    {
        if (CompletedTrips.ToContract(leg) is not { } trip) return;

        // Resolved when needed, not injected: a handler may itself read trips through this module.
        foreach (var handler in services.GetServices<ITripCompletedHandler>())
        {
            try
            {
                await handler.HandleAsync(trip, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "{Handler} failed for trip {TripId}; it will be repaired later.", handler.GetType().Name, trip.TripId);
            }
        }
    }
}

/// <summary>Completed trips as other modules see them.</summary>
public sealed class CompletedTrips(IDeliveryLegRepository legs) : ICompletedTrips
{
    public async Task<IReadOnlyList<CompletedTrip>> ListForOrderAsync(string orderId, CancellationToken ct = default) =>
        (await legs.ListForOrderAsync(orderId, ct)).Select(ToContract).OfType<CompletedTrip>().ToList();

    public async Task<IReadOnlyList<CompletedTrip>> ListCompletedSinceAsync(DateTimeOffset since, int limit, CancellationToken ct = default) =>
        (await legs.ListCompletedSinceAsync(since, limit, ct)).Select(ToContract).OfType<CompletedTrip>().ToList();

    internal static CompletedTrip? ToContract(DeliveryLeg leg) =>
        leg is { Status: LegStatus.Completed, RiderUserId: { } rider, RiderPayMinor: { } pay, CompletedAtUtc: { } at }
            ? new CompletedTrip(leg.Id, leg.OrderId, leg.Kind.ToString(), rider, pay, leg.Currency, at, leg.ChargedToTailor)
            : null;
}

/// <summary>Custody of an order's fabric, read from each trip's verified handovers.</summary>
public sealed class FabricCustody(IDeliveryLegRepository legs) : IFabricCustody
{
    public async Task<IReadOnlyList<TripCustody>> ListForOrderAsync(string orderId, CancellationToken ct = default) =>
        (await legs.ListForOrderAsync(orderId, ct)).Select(ToContract).ToList();

    internal static TripCustody ToContract(DeliveryLeg leg)
    {
        var pickup = leg.Handovers.FirstOrDefault(h => h.Stage == HandoverStage.Pickup);
        var dropoff = leg.Handovers.FirstOrDefault(h => h.Stage == HandoverStage.Dropoff);
        return new TripCustody(
            leg.Id, leg.Kind.ToString(), leg.Status.ToString(), pickup?.RiderUserId ?? leg.RiderUserId,
            pickup?.RecordedAtUtc ?? leg.PickedUpAtUtc, dropoff?.RecordedAtUtc ?? leg.DroppedOffAtUtc,
            leg.Handovers.Where(h => h.Stage != HandoverStage.Dropoff).OrderBy(h => h.RecordedAtUtc).Select(h => h.RiderUserId).Distinct().ToList());
    }
}

/// <summary>
/// Runs every few seconds: ends offers whose 30 seconds are up and asks the next rider, searches again for trips that
/// found nobody, plans any trip an order is waiting for but doesn't have (for example after a crash), and moves orders
/// whose verified handover didn't reach them. Tells admins about riders who stopped moving, with or without the goods.
/// </summary>
public sealed class DispatchSweep(
    IDeliveryLegRepository legs,
    LegDispatcher dispatcher,
    OrderDispatchListener listener,
    HandoverFollowUp handovers,
    IOrderWorkflow orders,
    INotificationPublisher notifications,
    ILogger<DispatchSweep> logger,
    TailorFitMetrics? metrics = null)
{
    private const int BatchSize = 100;

    public async Task RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        foreach (var legId in await legs.ListDueAsync(now, BatchSize, ct))
        {
            var leg = await legs.FindAsync(legId, ct);
            if (leg is null) continue;
            using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = leg.OrderId, ["tripId"] = leg.Id });
            if (leg.ExpirePendingOffer(now))
            {
                if (!await legs.TrySaveChangesAsync(ct)) continue;
                metrics?.RecordDispatchOfferExpired();
            }
            await dispatcher.TryOfferAsync(leg, now, ct: ct);
        }

        for (var skip = 0; ; skip += BatchSize)
        {
            var awaiting = await orders.ListAwaitingRidersAsync(BatchSize, skip, ct);
            if (awaiting.Count == 0) break;
            foreach (var orderId in awaiting)
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = orderId });
                try
                {
                    await listener.PlanAsync(orderId, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not plan the trips for order {OrderId}; will retry next run.", orderId);
                }
            }
            if (awaiting.Count < BatchSize) break;
        }

        foreach (var leg in await legs.ListOrderMovesDueAsync(BatchSize, ct))
        {
            using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = leg.OrderId, ["tripId"] = leg.Id });
            try
            {
                await handovers.ApplyAsync(leg, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Could not move order {OrderId} after trip {LegId}'s handover; will retry next run.", leg.OrderId, leg.Id);
            }
        }

        for (var skip = 0; ; skip += BatchSize)
        {
            var openOrderIds = await legs.ListOpenOrderIdsAsync(BatchSize, skip, ct);
            if (openOrderIds.Count == 0) break;
            foreach (var orderId in openOrderIds)
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = orderId });
                try
                {
                    await listener.ReconcileOrderAsync(orderId, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogError(ex, "Could not reconcile open trips for order {OrderId}; will retry next run.", orderId);
                }
            }
            if (openOrderIds.Count < BatchSize) break;
        }

        foreach (var legId in await legs.ListStalledAsync(now - DeliveryLeg.CollectWithin, now - DeliveryLeg.DeliverWithin, BatchSize, ct))
            await AlertStalledAsync(legId, now, ct);

        metrics?.SetUnassignedTrips(await legs.CountUnassignedAsync(now, ct));
    }

    private async Task AlertStalledAsync(string legId, DateTimeOffset now, CancellationToken ct)
    {
        var leg = await legs.FindAsync(legId, ct);
        if (leg is null || !leg.RaiseStalled(now) || !await legs.TrySaveChangesAsync(ct)) return;

        var what = LegDispatcher.Describe(leg.Kind);
        await notifications.NotifyRoleAsync("Admin", "Rider not moving",
            leg.PickedUpAtUtc is null
                ? $"Order {leg.OrderId}: the rider took the {what} more than {DeliveryLeg.CollectWithin.TotalHours:0} hours ago and hasn't collected it. Call them, or give the trip to another rider."
                : $"Order {leg.OrderId}: the {what} has been on the road for more than {DeliveryLeg.DeliverWithin.TotalHours:0} hours and isn't handed over. Call the rider who has it.",
            link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
    }
}
