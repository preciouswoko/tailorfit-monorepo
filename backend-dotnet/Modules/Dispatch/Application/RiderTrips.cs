using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>The jobs waiting for the signed-in rider's answer.</summary>
public sealed class ListMyTripOffers(IDeliveryLegRepository legs, TimeProvider clock)
{
    public async Task<IReadOnlyList<RiderTripOfferResponse>> HandleAsync(string riderUserId, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        return (await legs.ListOfferedToAsync(riderUserId, ct))
            .Select(l => (Leg: l, Offer: l.PendingOffer))
            .Where(x => x.Offer is not null && x.Offer.RiderUserId == riderUserId && x.Offer.ExpiresAtUtc >= now)
            .Select(x => DispatchMapper.ToOffer(x.Leg, x.Offer!))
            .ToList();
    }
}

/// <summary>
/// The rider takes the job: they must still be online and allowed to work, and answer within the offer window. Their pay
/// for the trip is fixed now, and they join the order so they can see the addresses and move its delivery states. The
/// answer carries the trip with both stops.
/// </summary>
public sealed class AcceptTripOffer(
    IDeliveryLegRepository legs,
    IRiderDirectory riders,
    RiderMatcher matcher,
    LegDispatcher dispatcher,
    IOrderWorkflow orders,
    INotificationPublisher notifications,
    TripStops stops,
    ILogger<AcceptTripOffer> logger,
    TimeProvider clock,
    TailorFitMetrics? metrics = null)
{
    public async Task<Result<TripOfferAnswerResponse>> HandleAsync(string riderUserId, string offerId, CancellationToken ct = default)
    {
        var leg = await legs.FindByOfferAsync(offerId, ct);
        if (leg is null || leg.Offers.All(o => o.Id != offerId || o.RiderUserId != riderUserId)) return Error.NotFound();

        var me = await riders.FindByUserAsync(riderUserId, ct);
        if (me is null || await matcher.MayTakeWorkAsync(me.RiderId, ct) is null) return Error.Conflict(DispatchMessages.NotAvailable);

        var now = clock.GetUtcNow();
        var refusal = leg.Accept(offerId, riderUserId, now);
        if (refusal == LegRefusal.NotFound) return Error.NotFound();
        if (refusal == LegRefusal.NoLongerOpen)
        {
            // An offer found expired here is closed now, and the next rider asked straight away.
            if (await legs.TrySaveChangesAsync(ct))
            {
                if (leg.Offers.Any(o => o.Id == offerId && o.Status == OfferStatus.Expired))
                    metrics?.RecordDispatchOfferExpired();
                await dispatcher.TryOfferAsync(leg, now, ct: ct);
            }
            return Error.Conflict(DispatchMessages.OfferClosed);
        }
        if (!await legs.TrySaveChangesAsync(ct)) return Error.Conflict(DispatchMessages.OfferClosed);

        var searchStartedAt = leg.SearchStartedAtForOffer(offerId, leg.CreatedAtUtc);
        metrics?.RecordDispatchAssignmentDuration(leg.Kind.ToString(), (now - searchStartedAt).TotalSeconds);
        await JoinOrderAsync(leg, riderUserId, ct);
        await TellCustomerAsync(leg, ct);
        return new TripOfferAnswerResponse(offerId, "Accepted", await stops.AddToAsync(DispatchMapper.ToRiderTrip(leg), leg, ct));
    }

    private async Task JoinOrderAsync(DeliveryLeg leg, string riderUserId, CancellationToken ct)
    {
        var joined = await orders.AddRiderAsync(leg.OrderId, riderUserId, ct);
        if (!joined.IsSuccess) joined = await orders.AddRiderAsync(leg.OrderId, riderUserId, ct);
        if (!joined.IsSuccess) logger.LogError("Rider could not be added to order {OrderId} after accepting trip {LegId}.", leg.OrderId, leg.Id);
    }

    private async Task TellCustomerAsync(DeliveryLeg leg, CancellationToken ct)
    {
        var order = await orders.FindForDispatchAsync(leg.OrderId, ct);
        if (order is null) return;

        var (title, body) = leg.Kind == LegKind.MaterialPickup
            ? ("Your rider is confirmed", $"Great news! A rider has accepted your fabric pickup for \"{order.Title}\" and will be with you soon.")
            : ("Your rider is confirmed", $"Great news! A rider will collect \"{order.Title}\" from your tailor and bring it to you.");
        var link = new NotificationLink(order.OrderId, leg.Id);
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", title, body, link: link, ct: ct);
        if (leg.Kind == LegKind.Delivery)
            await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Rider on the way",
                $"A rider is coming to collect \"{order.Title}\". Please have it packed and ready.", link: link, ct: ct);
    }
}

/// <summary>The rider passes on a job; the next nearest rider is asked straight away.</summary>
public sealed class DeclineTripOffer(IDeliveryLegRepository legs, LegDispatcher dispatcher, TimeProvider clock)
{
    public async Task<Result<TripOfferAnswerResponse>> HandleAsync(string riderUserId, string offerId, CancellationToken ct = default)
    {
        var leg = await legs.FindByOfferAsync(offerId, ct);
        if (leg is null) return Error.NotFound();

        var now = clock.GetUtcNow();
        var refusal = leg.Decline(offerId, riderUserId, now);
        if (refusal == LegRefusal.NotFound) return Error.NotFound();
        if (refusal == LegRefusal.NoLongerOpen) return Error.Conflict(DispatchMessages.OfferClosed);
        if (!await legs.TrySaveChangesAsync(ct)) return Error.Conflict(DispatchMessages.ChangedConcurrently);

        await dispatcher.TryOfferAsync(leg, now, ct: ct);
        return new TripOfferAnswerResponse(offerId, "Declined", null);
    }
}

/// <summary>
/// Goods the signed-in rider still has after their trip was given to another rider, with the code they read out when they
/// pass them on and who to meet.
/// </summary>
public sealed class ListGoodsToPassOn(IDeliveryLegRepository legs, IUserDirectory users)
{
    public async Task<IReadOnlyList<GoodsToPassOnResponse>> HandleAsync(string riderUserId, CancellationToken ct = default)
    {
        var held = await legs.ListGoodsHeldByAsync(riderUserId, ct);
        var next = held.Select(l => l.RiderUserId).OfType<string>().Distinct().ToList();
        var contacts = next.Count == 0
            ? new Dictionary<string, UserContact>()
            : (await users.GetContactsAsync(next, ct)).ToDictionary(c => c.UserId, StringComparer.Ordinal);
        return held.Select(l =>
        {
            var rider = l.RiderUserId is { } id ? contacts.GetValueOrDefault(id) : null;
            return new GoodsToPassOnResponse(l.Id, l.OrderId, l.Kind.ToString(), l.TransferCode ?? string.Empty,
                rider?.FullName.Trim().Split(' ')[0], rider?.PhoneNumber);
        }).ToList();
    }
}

/// <summary>The rider's trips: active (assigned) or completed and cancelled ones they held.</summary>
public sealed class ListMyTrips(IDeliveryLegRepository legs)
{
    public static readonly string[] Groups = ["Active", "Completed", "Cancelled"];

    public async Task<Result<PagedResponse<RiderTripResponse>>> HandleAsync(
        string riderUserId, string? group, PageRequest page, CancellationToken ct = default)
    {
        LegStatus[]? statuses = group?.Trim().ToLowerInvariant() switch
        {
            null or "" => [LegStatus.Assigned, LegStatus.Completed, LegStatus.Cancelled],
            "active" => [LegStatus.Assigned],
            "completed" => [LegStatus.Completed],
            "cancelled" => [LegStatus.Cancelled],
            _ => null
        };
        if (statuses is null) return Error.Validation($"group must be one of {string.Join(", ", Groups)}.");

        var (items, total) = await legs.ListForRiderAsync(riderUserId, statuses, page, ct);
        return new PagedResponse<RiderTripResponse>(items.Select(DispatchMapper.ToRiderTrip).ToList(), page.Page, page.PageSize, total);
    }
}
