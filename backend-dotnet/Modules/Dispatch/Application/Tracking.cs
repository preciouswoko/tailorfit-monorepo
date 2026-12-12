using Microsoft.Extensions.Caching.Memory;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// When the rider should reach their next stop. Road routes cost money, so one is asked for at most once a minute per
/// trip and stop, or sooner when the rider has moved more than 500 m; in between the cached route is scaled by how
/// far the rider still is. Without a route the straight-line distance is used at city speed, marked as an estimate.
/// </summary>
public sealed class TripEtaCalculator(IRoutePlanner routes, IMemoryCache cache, TimeProvider clock)
{
    public static readonly TimeSpan RouteReuse = TimeSpan.FromMinutes(1);
    private const double ReuseWithinMeters = 500;
    private const double RoadFactor = 1.3;
    private const double CityMetersPerSecond = 20_000 / 3600.0;

    private sealed record CachedRoute(double FromLatitude, double FromLongitude, double StraightMeters, RouteEstimate Route);

    public async Task<TripEtaResponse?> EstimateAsync(DeliveryLeg leg, RiderPosition rider, CancellationToken ct = default)
    {
        if (leg.NextHandover is not { } toward) return null;

        var (stopLat, stopLng) = leg.NextStop;
        var straight = Geo.DistanceMeters(rider.Latitude, rider.Longitude, stopLat, stopLng);
        var key = $"dispatch:eta:{leg.Id}:{toward}";
        var now = clock.GetUtcNow();

        if (cache.TryGetValue(key, out CachedRoute? cached)
            && Geo.DistanceMeters(cached!.FromLatitude, cached.FromLongitude, rider.Latitude, rider.Longitude) <= ReuseWithinMeters)
            return Respond(toward, Scale(cached, straight), "Route", now);

        RouteEstimate? route = null;
        if (routes.IsConfigured)
            route = await routes.DriveAsync(new GeoCoordinate(rider.Latitude, rider.Longitude), new GeoCoordinate(stopLat, stopLng), ct);

        if (route is null)
        {
            var meters = (long)Math.Round(straight * RoadFactor);
            return Respond(toward, new RouteEstimate(meters, (int)Math.Ceiling(meters / CityMetersPerSecond)), "Estimate", now);
        }

        cache.Set(key, new CachedRoute(rider.Latitude, rider.Longitude, straight, route), RouteReuse);
        return Respond(toward, route, "Route", now);
    }

    /// <summary>The cached route, shrunk in proportion to how much nearer the rider has got.</summary>
    private static RouteEstimate Scale(CachedRoute cached, double straightNow)
    {
        if (cached.StraightMeters < 1) return cached.Route;
        var ratio = Math.Clamp(straightNow / cached.StraightMeters, 0, 1.5);
        return new RouteEstimate((long)Math.Round(cached.Route.DistanceMeters * ratio), (int)Math.Ceiling(cached.Route.DurationSeconds * ratio));
    }

    private static TripEtaResponse Respond(HandoverStage toward, RouteEstimate route, string source, DateTimeOffset now) =>
        new(toward.ToString(), route.DistanceMeters, route.DurationSeconds, now.AddSeconds(route.DurationSeconds), source);
}

internal static class Geo
{
    public static double DistanceMeters(double lat1, double lng1, double lat2, double lng2)
    {
        const double earthRadiusMeters = 6_371_000;
        static double Rad(double degrees) => degrees * Math.PI / 180;
        var dLat = Rad(lat2 - lat1);
        var dLng = Rad(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2)
            + Math.Cos(Rad(lat1)) * Math.Cos(Rad(lat2)) * Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return earthRadiusMeters * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }
}

/// <summary>Who is looking at an order's tracking: one of its two parties, or an admin (who sees everything but holds no code).</summary>
internal sealed record TrackingViewer(HandoverParty? Party)
{
    public bool IsAdmin => Party is null;

    public bool MaySeeRider(DeliveryLeg leg) => Party is not { } p ? leg.Status == LegStatus.Assigned : leg.MaySeeRiderPosition(p);

    public bool MaySeeEta(DeliveryLeg leg) => Party is not { } p ? leg.Status == LegStatus.Assigned : leg.MaySeeArrivalTime(p);

    /// <summary>The customer sees every handover photo; the tailor only those of handovers they took part in.</summary>
    public bool MaySeePhoto(DeliveryLeg leg, HandoverStage stage) =>
        Party is not { } p || p == HandoverParty.Customer || leg.CodeHolder(stage) == p;
}

/// <summary>
/// An order's trips as its customer, its tailor or an admin follow them: stage, the caller's handover code, the
/// rider's last position and ETA where the caller may see them, and the handover photos. Everyone else gets 404.
/// </summary>
public sealed class GetOrderTracking(
    IDeliveryLegRepository legs,
    IOrderWorkflow orders,
    IRiderDirectory riders,
    TripEtaCalculator eta,
    IObjectStorage storage,
    HandoverPinPolicy pins,
    TimeProvider clock)
{
    /// <summary>A position older than this is flagged stale: two location pings were missed.</summary>
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(20);

    public async Task<Result<OrderTrackingResponse>> HandleAsync(string userId, string role, string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForDispatchAsync(orderId, ct);
        if (order is null) return Error.NotFound();
        TrackingViewer? viewer = role switch
        {
            "Admin" => new TrackingViewer(null),
            "Customer" when order.CustomerUserId == userId => new TrackingViewer(HandoverParty.Customer),
            "Tailor" when order.TailorUserId == userId => new TrackingViewer(HandoverParty.Tailor),
            _ => null
        };
        if (viewer is null) return Error.NotFound();

        var trips = new List<TripTrackingResponse>();
        foreach (var leg in await legs.ListForOrderAsync(orderId, ct))
            trips.Add(await TrackAsync(leg, viewer, ct));
        return new OrderTrackingResponse(order.OrderId, order.Status, trips, await pins.CustomerRequiresPinAsync(order.CustomerUserId, ct));
    }

    private async Task<TripTrackingResponse> TrackAsync(DeliveryLeg leg, TrackingViewer viewer, CancellationToken ct)
    {
        RiderReference? rider = null;
        RiderPosition? position = null;
        if (leg is { Status: LegStatus.Assigned, RiderId: { } riderId })
        {
            rider = await riders.FindAsync(riderId, ct);
            if (viewer.MaySeeRider(leg) || viewer.MaySeeEta(leg)) position = await riders.FindPositionAsync(riderId, ct);
        }

        var now = clock.GetUtcNow();
        RiderLocationResponse? location = null;
        if (position is not null && viewer.MaySeeRider(leg))
        {
            var age = now - position.RecordedAtUtc;
            location = new RiderLocationResponse(position.Latitude, position.Longitude, position.RecordedAtUtc,
                (int)Math.Max(0, age.TotalSeconds), age > StaleAfter);
        }
        var arrival = position is not null && viewer.MaySeeEta(leg) ? await eta.EstimateAsync(leg, position, ct) : null;

        return new TripTrackingResponse(
            leg.Id, leg.Kind.ToString(), leg.Status.ToString(), DispatchMapper.StageOf(leg), rider?.VehicleType,
            viewer.Party is { } party ? leg.CodeFor(party) : null,
            location, arrival, leg.PickedUpAtUtc, leg.CompletedAtUtc,
            leg.Handovers.OrderBy(h => h.RecordedAtUtc)
                .Select(h => new HandoverResponse(h.Stage.ToString(), h.RecordedAtUtc,
                    h.PhotoObjectKey is { } key && storage.IsConfigured && viewer.MaySeePhoto(leg, h.Stage) ? storage.CreatePresignedGetUrl(key) : null))
                .ToList(),
            leg.AwaitingCustomer,
            leg.Status == LegStatus.Searching && !leg.AwaitingCustomer ? leg.NextSearchAtUtc : null,
            leg.CustomerUnavailableAtUtc,
            leg.ReturningToTailor);
    }
}

/// <summary>
/// Streams each accepted rider location to the people following that rider's active trips, as the SignalR event
/// TripLocation sent to each person's own group (derived from their JWT). The customer gets the position; the tailor
/// gets it only while the rider comes to collect a garment, and otherwise just the ETA when the rider heads to them.
/// </summary>
public sealed class RiderLocationBroadcaster(
    IDeliveryLegRepository legs,
    IOrderWorkflow orders,
    TripEtaCalculator eta,
    ILiveUpdates live) : IRiderLocationListener
{
    public const string EventName = "TripLocation";

    public async Task OnLocationAsync(string riderUserId, RiderPosition position, CancellationToken ct = default)
    {
        foreach (var leg in await legs.ListActiveForRiderAsync(riderUserId, ct))
        {
            var order = await orders.FindForDispatchAsync(leg.OrderId, ct);
            if (order is null) continue;

            var arrival = await eta.EstimateAsync(leg, position, ct);
            foreach (var (userId, party) in new[] { (order.CustomerUserId, HandoverParty.Customer), (order.TailorUserId, HandoverParty.Tailor) })
            {
                var seesRider = leg.MaySeeRiderPosition(party);
                var seesEta = leg.MaySeeArrivalTime(party);
                if (!seesRider && !seesEta) continue;

                await live.SendToUserAsync(userId, EventName, new TripLocationEvent(
                    leg.OrderId, leg.Id, leg.Kind.ToString(), DispatchMapper.StageOf(leg),
                    seesRider ? position.Latitude : null, seesRider ? position.Longitude : null, position.RecordedAtUtc,
                    seesEta ? arrival : null), ct);
            }
        }
    }
}

/// <summary>One of the signed-in rider's trips, with its stops while active, its next handover and whether that needs a PIN.</summary>
public sealed class GetMyTrip(IDeliveryLegRepository legs, IOrderWorkflow orders, HandoverPinPolicy pins, TripStops stops)
{
    public async Task<Result<RiderTripResponse>> HandleAsync(string riderUserId, string tripId, CancellationToken ct = default)
    {
        var leg = await legs.FindAsync(tripId, ct);
        if (leg is null || leg.RiderUserId != riderUserId) return Error.NotFound();

        var trip = await stops.AddToAsync(DispatchMapper.ToRiderTrip(leg), leg, ct);
        if (leg.NextHandover is not { } next || await orders.FindForDispatchAsync(leg.OrderId, ct) is not { } order) return trip;
        return trip with { NextHandoverNeedsPin = await pins.IsRequiredAsync(leg, next, order.CustomerUserId, ct) };
    }
}
