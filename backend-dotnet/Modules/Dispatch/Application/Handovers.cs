using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// Which order states a handover may be recorded in, and where a verified handover moves the order (T21). The fabric
/// reaching the tailor moves it to MaterialReceived, which pays the tailor's advance and locks cancellation (T24).
/// </summary>
internal static class HandoverOrderRules
{
    public static (IReadOnlyCollection<string> AllowedIn, string? MovesTo) For(DeliveryLeg leg, HandoverStage stage) => (leg.Kind, stage) switch
    {
        // One rider passes the goods to another on the way: allowed whenever the drop-off is, and the order doesn't move.
        (_, HandoverStage.Transfer) => (For(leg, HandoverStage.Dropoff).AllowedIn, null),
        (LegKind.MaterialPickup, HandoverStage.Pickup) => (["MaterialPickup"], null),
        (LegKind.MaterialPickup, HandoverStage.Dropoff) => (["MaterialPickup"], "MaterialReceived"),
        // An admin may already have moved the order out for delivery; the pickup is still recorded.
        (LegKind.Delivery, HandoverStage.Pickup) => (["ReadyForPickup", "OutForDelivery"], "OutForDelivery"),
        // The customer wasn't there: the garment is back at the workshop and waits for a new time (T29).
        (LegKind.Delivery, HandoverStage.Dropoff) when leg.ReturningToTailor => (["OutForDelivery"], "ReadyForPickup"),
        (LegKind.Delivery, HandoverStage.Dropoff) => (["OutForDelivery"], "Delivered"),
        // A remake (T29): the garment reaching the tailor restarts the sewing.
        (LegKind.Return, HandoverStage.Pickup) => (["Rework"], null),
        (LegKind.Return, HandoverStage.Dropoff) => (["Rework"], "Sewing"),
        // The fabric going home after a cancellation doesn't move the order; the trip simply ends at drop-off.
        _ => (["Cancelled"], null)
    };

    public static bool TryParseStage(string? value, out HandoverStage stage) => WireEnum.TryParse(value, out stage);
}

internal static class HandoverMessages
{
    public const string BadStage = "stage must be pickup, dropoff or transfer.";
    public const string CollectFirst = "Collect the item first: the pickup handover isn't recorded yet.";
    public const string AlreadyDone = "This handover is already recorded.";
    public const string NotActive = "This trip isn't active, so there is no handover to record.";
    public const string PhotoMissing = "That photo wasn't uploaded for this handover. Upload it first, or leave photoKey out.";

    public const string TransferFirst = "Take the item from the rider who has it first, with their 4-digit code.";
    public const string FabricPhotoNeeded = "The tailor must photograph the customer's fabric before you take it. Ask them to add it in their app, or add a photo here.";

    public static string OutOfOrder(HandoverStage next, HandoverStage asked) => (next, asked) switch
    {
        (HandoverStage.Transfer, HandoverStage.Dropoff) => TransferFirst,
        (HandoverStage.Pickup, _) => CollectFirst,
        _ => AlreadyDone
    };

    public static string OnHold(string status) =>
        $"This order is {status}, so the handover can't be recorded now. Please contact TailorFit support.";

    public static string WrongCode(int left) =>
        $"That code doesn't match. Ask them to read out the 4-digit code shown in their TailorFit app. {left} {(left == 1 ? "try" : "tries")} left.";

    public static string Locked(DateTimeOffset until) =>
        $"Too many wrong codes. For safety, this handover is paused until {until:HH:mm} UTC and a new code has been sent to the other person.";
}

/// <summary>Gives the assigned rider a pre-signed URL for an optional photo of the goods at their next handover.</summary>
public sealed class RequestHandoverPhotoUpload(IDeliveryLegRepository legs, IObjectStorage storage)
{
    public static readonly IReadOnlyDictionary<string, string> AllowedContentTypes = new Dictionary<string, string>
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
        ["image/heic"] = "heic"
    };

    public async Task<Result<HandoverPhotoUploadResponse>> HandleAsync(
        string riderUserId, string tripId, string? stageName, HandoverPhotoUploadRequest request, CancellationToken ct = default)
    {
        if (!HandoverOrderRules.TryParseStage(stageName, out var stage)) return Error.Validation(HandoverMessages.BadStage);
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!AllowedContentTypes.TryGetValue(contentType, out var extension))
            return Error.Validation($"contentType must be one of {string.Join(", ", AllowedContentTypes.Keys)}.");

        var leg = await legs.FindAsync(tripId, ct);
        if (leg is null || leg.RiderUserId != riderUserId) return Error.NotFound();
        if (leg.NextHandover is null) return Error.Conflict(HandoverMessages.NotActive);
        if (leg.NextHandover is { } next && next != stage) return Error.Conflict(HandoverMessages.OutOfOrder(next, stage));
        if (!storage.IsConfigured) return Error.Unavailable("Photo storage is not configured.");

        var key = $"{leg.PhotoFolder(stage)}{Guid.NewGuid():N}.{extension}";
        return new HandoverPhotoUploadResponse(key, storage.CreatePresignedPutUrl(key, contentType));
    }
}

/// <summary>
/// The rider records a handover with the code the other person read out (not needed for the customer's handovers when
/// they turned their PIN off), optionally with a photo of the goods they uploaded. A verified
/// handover moves the order (fabric at the tailor, garment out for delivery, garment delivered) as the platform; that
/// move is remembered on the trip until it succeeds, so it is never lost.
/// </summary>
public sealed class ConfirmHandover(
    IDeliveryLegRepository legs,
    IObjectStorage storage,
    IOrderWorkflow orders,
    HandoverFollowUp followUp,
    TripCompletedPublisher completed,
    OrderDispatchListener listener,
    HandoverPinPolicy pins,
    INotificationPublisher notifications,
    TripStops stops,
    IFabricReturns fabricReturns,
    RiderRelease release,
    TimeProvider clock)
{
    public async Task<Result<RiderTripResponse>> HandleAsync(
        string riderUserId, string tripId, string? stageName, ConfirmHandoverRequest request, CancellationToken ct = default)
    {
        if (!HandoverOrderRules.TryParseStage(stageName, out var stage)) return Error.Validation(HandoverMessages.BadStage);
        if (!ValidPosition(request.Latitude, request.Longitude))
            return Error.Validation("Send both latitude (-90 to 90) and longitude (-180 to 180), or neither.");

        var leg = await legs.FindAsync(tripId, ct);
        if (leg is null || leg.RiderUserId != riderUserId) return Error.NotFound();
        if (leg.NextHandover is null) return Error.Conflict(HandoverMessages.NotActive);
        if (leg.NextHandover is { } due && due != stage) return Error.Conflict(HandoverMessages.OutOfOrder(due, stage));

        var photoKey = string.IsNullOrWhiteSpace(request.PhotoKey) ? null : request.PhotoKey.Trim();
        if (photoKey is not null)
        {
            if (!storage.IsConfigured) return Error.Unavailable("Photo storage is not configured.");
            if (!photoKey.StartsWith(leg.PhotoFolder(stage), StringComparison.Ordinal) || !await storage.ExistsAsync(photoKey, ct))
                return Error.Validation(HandoverMessages.PhotoMissing);
        }

        var (allowedIn, movesTo) = HandoverOrderRules.For(leg, stage);
        var order = await orders.FindForDispatchAsync(leg.OrderId, ct);
        if (order is null) return Error.NotFound();
        if (!allowedIn.Contains(order.Status)) return Error.Conflict(HandoverMessages.OnHold(order.Status));

        var takesFabricHome = leg.Kind == LegKind.FabricReturn && stage == HandoverStage.Pickup;
        if (takesFabricHome && photoKey is null && await fabricReturns.NeedsPhotoAsync(leg.OrderId, ct))
            return Error.Validation(HandoverMessages.FabricPhotoNeeded);

        var pinRequired = await pins.IsRequiredAsync(leg, stage, order.CustomerUserId, ct);
        if (pinRequired && string.IsNullOrWhiteSpace(request.Code))
            return Error.Validation("code is required: the 4 digits the other person reads out.");

        var goodsFrom = leg.GoodsWithRiderUserId;
        var outcome = leg.RecordHandover(
            stage, riderUserId, request.Code, photoKey, request.Latitude, request.Longitude, clock.GetUtcNow(), pinRequired);
        if (outcome.Result == HandoverResult.Verified && movesTo is not null) leg.ExpectOrderMove(movesTo);
        var changed = outcome.Result is HandoverResult.Verified or HandoverResult.WrongCode or HandoverResult.Locked;
        if (changed && !await legs.TrySaveChangesAsync(ct))
            return Error.Conflict(DispatchMessages.ChangedConcurrently);

        switch (outcome.Result)
        {
            case HandoverResult.WrongCode:
                return Error.Validation(HandoverMessages.WrongCode(outcome.AttemptsLeft));
            case HandoverResult.Locked:
                if (outcome.CodeReplaced) await TellCodeReplacedAsync(leg, stage, order, ct);
                return Error.TooManyRequests(HandoverMessages.Locked(outcome.LockedUntilUtc!.Value));
            case HandoverResult.NotYourTrip:
                return Error.NotFound();
            case HandoverResult.NotActive:
                return Error.Conflict(HandoverMessages.NotActive);
            case HandoverResult.OutOfOrder:
                return Error.Conflict(HandoverMessages.AlreadyDone);
        }

        await followUp.ApplyAsync(leg, ct);
        if (takesFabricHome) await fabricReturns.RecordCollectedAsync(leg.OrderId, ct);
        if (stage == HandoverStage.Transfer && goodsFrom is not null) await release.AfterTransferAsync(leg, goodsFrom, ct);
        if (leg.Kind == LegKind.FabricReturn && stage == HandoverStage.Dropoff) await FinishFabricReturnAsync(leg, order, ct);
        if (leg.Kind == LegKind.MaterialPickup && stage == HandoverStage.Pickup) await TellFabricOnTheWayAsync(order, ct);
        var trip = await stops.AddToAsync(DispatchMapper.ToRiderTrip(leg), leg, ct);
        return leg.NextHandover is { } next ? trip with { NextHandoverNeedsPin = await pins.IsRequiredAsync(leg, next, order.CustomerUserId, ct) } : trip;
    }

    /// <summary>
    /// The fabric is home (or, when the customer wasn't there, back at the workshop and waiting for a new time): the trip
    /// ends and the rider is paid.
    /// </summary>
    private async Task FinishFabricReturnAsync(DeliveryLeg leg, OrderDispatchInfo order, CancellationToken ct)
    {
        leg.Complete(clock.GetUtcNow());
        if (!await legs.TrySaveChangesAsync(ct)) return;
        await completed.PublishAsync(leg, ct);
        if (leg.ReturningToTailor) await listener.ReturnFabricAsync(leg.OrderId, ct);
        else
        {
            await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Fabric returned",
                $"Your fabric for \"{order.Title}\" is back with you.", link: new NotificationLink(order.OrderId), ct: ct);
        }
    }

    internal static bool ValidPosition(double? latitude, double? longitude) =>
        (latitude, longitude) switch
        {
            (null, null) => true,
            ({ } lat, { } lng) => double.IsFinite(lat) && double.IsFinite(lng) && lat is >= -90 and <= 90 && lng is >= -180 and <= 180,
            _ => false
        };

    private async Task TellFabricOnTheWayAsync(OrderDispatchInfo order, CancellationToken ct)
    {
        await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Fabric collected",
            $"Your rider has collected the fabric for \"{order.Title}\" and is taking it to your tailor.",
            link: new NotificationLink(order.OrderId), ct: ct);
        await notifications.NotifyUserAsync(order.TailorUserId, "Tailor", "Fabric on its way",
            $"A rider is bringing the customer's fabric for \"{order.Title}\". Have your handover code ready.",
            link: new NotificationLink(order.OrderId), ct: ct);
    }

    /// <summary>The person holding the code is told it changed (never the code itself, which stays in the app); admins hear of it.</summary>
    private async Task TellCodeReplacedAsync(DeliveryLeg leg, HandoverStage stage, OrderDispatchInfo order, CancellationToken ct)
    {
        var (userId, role) = leg.CodeHolder(stage) switch
        {
            HandoverParty.Customer => (order.CustomerUserId, "Customer"),
            HandoverParty.Rider => (leg.GoodsWithRiderUserId!, "Rider"),
            _ => (order.TailorUserId, "Tailor")
        };
        await notifications.NotifyUserAsync(userId, role, "New handover code",
            $"The rider entered the wrong code too many times for \"{order.Title}\", so we've made a new one. Open the order to see it. " +
            "Only read it out to the rider in person.", link: new NotificationLink(order.OrderId), ct: ct);
        await notifications.NotifyRoleAsync("Admin", "Handover code locked",
            $"Too many wrong {stage.ToString().ToLowerInvariant()} codes on trip {leg.Id} (order {leg.OrderId}). The code was replaced.",
            link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
    }
}

/// <summary>
/// Moves the order after a verified handover, as the platform. If the move fails it stays due on the trip and
/// <see cref="DispatchSweep"/> tries again; it is dropped only when the order has already moved, ended, or moved on
/// some other way (an admin recorded it), and is kept while the order is disputed so it resumes once settled.
/// </summary>
public sealed class HandoverFollowUp(
    IOrderWorkflow orders, IDeliveryLegRepository legs, TripCompletedPublisher completed, LegPlanner planner, TimeProvider clock,
    ILogger<HandoverFollowUp> logger)
{
    private static readonly string[] Ended = ["Completed", "Cancelled"];

    public async Task ApplyAsync(DeliveryLeg leg, CancellationToken ct = default)
    {
        if (leg.OrderMoveDue is not { } to) return;
        // The rider who really recorded the drop-off or pickup, even if the trip has changed hands since.
        var rider = leg.Handovers.OrderBy(h => h.RecordedAtUtc).LastOrDefault()?.RiderUserId ?? leg.RiderUserId;

        var order = await orders.FindForDispatchAsync(leg.OrderId, ct);
        if (order is not null && order.Status != to && !Ended.Contains(order.Status))
        {
            var moved = rider is null
                ? await orders.ApplySystemTransitionAsync(leg.OrderId, to, "Handover recorded in the app.", ct)
                : await orders.ApplyRiderHandoverAsync(leg.OrderId, to, rider, ct);
            if (!moved.IsSuccess)
            {
                var now = await orders.FindForDispatchAsync(leg.OrderId, ct);
                if (now?.Status == "Disputed" || moved.Error!.Kind != ErrorKind.Conflict)
                {
                    logger.LogWarning("Order {OrderId} could not move to {Status} after trip {LegId}'s handover; will retry.", leg.OrderId, to, leg.Id);
                    return;
                }
            }
        }

        // The order move ran its own handlers (dispatch may have completed this trip) and may have reloaded the trip.
        var current = await legs.FindAsync(leg.Id, ct);
        if (current is null) return;
        var shouldPublish = false;
        if (current.IsOpen && current.DroppedOffAtUtc is not null && current.Status == LegStatus.Assigned)
        {
            var latestOrder = await orders.FindForDispatchAsync(leg.OrderId, ct);
            if (latestOrder is not null && (latestOrder.Status == to || Ended.Contains(latestOrder.Status)))
            {
                current.Complete(clock.GetUtcNow());
                shouldPublish = true;
            }
        }
        if (current.OrderMoveDue is null && !shouldPublish) return;
        current.OrderMoveDone();
        if (await legs.TrySaveChangesAsync(ct) && shouldPublish)
        {
            await completed.PublishAsync(current, ct);
            // A garment the customer couldn't take is back at the workshop: its next trip waits for them (T29).
            if (current.ReturningToTailor && await orders.FindForDispatchAsync(current.OrderId, ct) is { Status: "ReadyForPickup" } back)
                await planner.EnsureAsync(back, current.Kind, ct);
        }
    }
}
