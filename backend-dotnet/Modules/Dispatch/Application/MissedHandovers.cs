using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// The rider is at the customer's stop and nobody is there to hand over or take the goods (T29, PRD section 8). The rider's
/// position must be within <see cref="MaxDistanceMeters"/> of the stop, so the attempt is verified and the rider is paid
/// for it.
/// <list type="bullet">
/// <item>Collecting from the customer (fabric, or a garment for a remake): the trip ends and a new one waits for the customer
/// to choose a time. After <see cref="MaxAttempts"/> missed fabric pickups the order is cancelled and the customer gets
/// back what riders didn't earn.</item>
/// <item>Delivering to the customer (garment, or fabric going home): the rider takes it back to the tailor's workshop, the
/// only holding point until there are hubs. A new trip waits for the customer. Finished garments are never cancelled for
/// this: after <see cref="MaxAttempts"/> misses the admins are asked to contact the customer.</item>
/// </list>
/// </summary>
public sealed class ReportCustomerUnavailable(
    IDeliveryLegRepository legs,
    IOrderWorkflow orders,
    OrderDispatchListener listener,
    TripCompletedPublisher completed,
    INotificationPublisher notifications,
    TripStops stops,
    TimeProvider clock)
{
    public const int MaxAttempts = 3;
    public const double MaxDistanceMeters = 300;
    public const int MaxNoteLength = 500;

    public async Task<Result<RiderTripResponse>> HandleAsync(
        string riderUserId, string tripId, CustomerUnavailableRequest request, CancellationToken ct = default)
    {
        if (request.Latitude is null || request.Longitude is null || !ConfirmHandover.ValidPosition(request.Latitude, request.Longitude))
            return Error.Validation("Send your latitude (-90 to 90) and longitude (-180 to 180), so we know you reached the address.");
        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        if (note?.Length > MaxNoteLength) return Error.Validation($"The note is too long (max {MaxNoteLength} characters).");

        var leg = await legs.FindAsync(tripId, ct);
        if (leg is null || leg.RiderUserId != riderUserId) return Error.NotFound();
        if (!leg.IsAtCustomerStop || leg.NextHandover is not { } stage)
            return Error.Conflict("You can report this only when you're at the customer's stop.");

        var order = await orders.FindForDispatchAsync(leg.OrderId, ct);
        if (order is null) return Error.NotFound();
        if (!HandoverOrderRules.For(leg, stage).AllowedIn.Contains(order.Status)) return Error.Conflict(HandoverMessages.OnHold(order.Status));

        var (stopLat, stopLng) = leg.NextStop;
        var meters = Geo.DistanceMeters(request.Latitude.Value, request.Longitude.Value, stopLat, stopLng);
        if (meters > MaxDistanceMeters)
            return Error.Validation($"You seem to be {Money.Km((long)meters)} from the address. Get within {MaxDistanceMeters:0} m and try again.");

        var now = clock.GetUtcNow();
        if (!leg.CustomerUnavailable(now)) return Error.Conflict("You can report this only when you're at the customer's stop.");
        if (!await legs.TrySaveChangesAsync(ct)) return Error.Conflict(DispatchMessages.ChangedConcurrently);

        var misses = (await legs.ListForOrderAsync(leg.OrderId, ct)).Count(l => l.Kind == leg.Kind && l.CustomerUnavailableAtUtc is not null);
        if (stage == HandoverStage.Pickup) await AfterMissedCollectionAsync(leg, order, misses, note, ct);
        else await AfterMissedDeliveryAsync(leg, order, misses, note, ct);

        return await stops.AddToAsync(DispatchMapper.ToRiderTrip(leg), leg, ct);
    }

    private async Task AfterMissedCollectionAsync(DeliveryLeg leg, OrderDispatchInfo order, int misses, string? note, CancellationToken ct)
    {
        await completed.PublishAsync(leg, ct);
        var what = leg.Kind == LegKind.MaterialPickup ? "your fabric" : "your garment for its remake";

        if (leg.Kind == LegKind.MaterialPickup && misses >= MaxAttempts)
        {
            var moved = await orders.ApplySystemTransitionAsync(order.OrderId, "Cancelled",
                $"The rider couldn't collect the fabric {misses} times because nobody was there.", ct);
            if (moved.IsSuccess) return;
        }

        await listener.PlanAsync(order.OrderId, ct);
        var left = MaxAttempts - misses;
        var warning = leg.Kind == LegKind.MaterialPickup && left > 0
            ? $" If we miss you {left} more {(left == 1 ? "time" : "times")}, the order will be cancelled and you'll be refunded, less the riders' trips."
            : string.Empty;
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "We missed you",
            $"Your rider came to collect {what} for \"{order.Title}\", but nobody was there. Open the order to choose a new time.{warning}",
            link: new NotificationLink(order.OrderId), ct: ct);
        if (leg.Kind != LegKind.MaterialPickup && misses >= MaxAttempts) await TellAdminsAsync(leg, order, misses, note, ct);
    }

    private async Task AfterMissedDeliveryAsync(DeliveryLeg leg, OrderDispatchInfo order, int misses, string? note, CancellationToken ct)
    {
        var what = leg.Kind == LegKind.FabricReturn ? "your fabric" : $"\"{order.Title}\"";
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "We missed you",
            $"Your rider tried to deliver {what}, but nobody was there. It's going back safely to your tailor's workshop. " +
            "Open the order to choose a new delivery time.", link: new NotificationLink(order.OrderId), ct: ct);
        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Coming back to you",
            $"The customer wasn't there, so the rider is bringing {(leg.Kind == LegKind.FabricReturn ? "the fabric" : "the garment")} for \"{order.Title}\" " +
            "back to your workshop. Please keep it safe and read out your handover code when the rider arrives.",
            link: new NotificationLink(order.OrderId), ct: ct);
        if (misses >= MaxAttempts) await TellAdminsAsync(leg, order, misses, note, ct);
    }

    private Task TellAdminsAsync(DeliveryLeg leg, OrderDispatchInfo order, int misses, string? note, CancellationToken ct) =>
        notifications.NotifyRoleAsync("Admin", "Customer keeps missing the rider",
            $"Order {order.OrderId}: the customer missed the {LegDispatcher.Describe(leg.Kind)} {misses} times. Please contact them." +
            (note is null ? string.Empty : $" Rider's note: {note}"), link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
}

/// <summary>
/// The customer chooses when the rider should come after a missed handover (T29): now, or a time up to 14 days ahead.
/// The search for a rider starts then.
/// </summary>
public sealed class RescheduleTrip(
    IDeliveryLegRepository legs, IOrderWorkflow orders, LegDispatcher dispatcher, GetOrderTracking tracking, TimeProvider clock)
{
    public async Task<Result<OrderTrackingResponse>> HandleAsync(
        string customerUserId, string orderId, RescheduleTripRequest request, CancellationToken ct = default)
    {
        var order = await orders.FindForDispatchAsync(orderId, ct);
        if (order is null || order.CustomerUserId != customerUserId) return Error.NotFound();

        var now = clock.GetUtcNow();
        var startAt = request.StartAtUtc is { } at && at > now ? at : now;
        if (startAt > now + DeliveryLeg.MaxRescheduleAhead)
            return Error.Validation($"Choose a time within {DeliveryLeg.MaxRescheduleAhead.TotalDays:0} days.");

        var leg = (await legs.ListForOrderAsync(orderId, ct)).FirstOrDefault(l => l.IsOpen && l.AwaitingCustomer);
        if (leg is null) return Error.Conflict("No trip on this order is waiting for you to choose a time.");
        if (!leg.Reschedule(startAt, now)) return Error.Conflict(DispatchMessages.ChangedConcurrently);
        if (!await legs.TrySaveChangesAsync(ct)) return Error.Conflict(DispatchMessages.ChangedConcurrently);
        if (startAt <= now) await dispatcher.TryOfferAsync(leg, now, ct: ct);

        return await tracking.HandleAsync(customerUserId, "Customer", orderId, ct);
    }
}
