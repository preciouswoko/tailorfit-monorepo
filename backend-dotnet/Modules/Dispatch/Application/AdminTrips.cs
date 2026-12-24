using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

public sealed class ListTrips(IDeliveryLegRepository legs)
{
    public async Task<Result<PagedResponse<AdminTripResponse>>> HandleAsync(
        string? status, string? orderId, PageRequest page, CancellationToken ct = default)
    {
        LegStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!WireEnum.TryParse<LegStatus>(status, out var parsed))
                return Error.Validation($"status must be one of {WireEnum.Names<LegStatus>()}.");
            filter = parsed;
        }

        var order = string.IsNullOrWhiteSpace(orderId) ? null : orderId.Trim();
        var (items, total) = await legs.SearchAsync(filter, order, page, ct);
        return new PagedResponse<AdminTripResponse>(items.Select(DispatchMapper.ToAdmin).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>One trip for operations, with links to its handover photos.</summary>
public sealed class GetTrip(IDeliveryLegRepository legs, IObjectStorage storage)
{
    public async Task<Result<AdminTripResponse>> HandleAsync(string tripId, CancellationToken ct = default)
    {
        var leg = await legs.FindAsync(tripId, ct);
        return leg is null ? Error.NotFound() : DispatchMapper.ToAdmin(leg, storage.IsConfigured ? storage : null);
    }
}

/// <summary>
/// An admin moves a trip to a named rider (who must be allowed to work right now), or sends it back to dispatch to find
/// the next rider. The previous rider leaves the order unless they carry another of its trips. Audit-logged.
/// </summary>
public sealed class ReassignTrip(
    IDeliveryLegRepository legs,
    RiderMatcher matcher,
    LegDispatcher dispatcher,
    IOrderWorkflow orders,
    RiderRelease release,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminTripResponse>> HandleAsync(
        string adminUserId, string tripId, ReassignTripRequest request, CancellationToken ct = default)
    {
        var reason = request.Reason?.Trim();
        if (string.IsNullOrEmpty(reason)) return Error.Validation("Give a reason for reassigning this trip.");
        if (reason.Length > DeliveryLeg.MaxReasonLength) return Error.Validation($"reason is too long (max {DeliveryLeg.MaxReasonLength} characters).");

        var leg = await legs.FindAsync(tripId, ct);
        if (leg is null) return Error.NotFound();
        if (!leg.IsOpen) return Error.Conflict($"A {leg.Status} trip can't be reassigned.");
        if (leg.DroppedOffAtUtc is not null) return Error.Conflict("This trip's drop-off has already been recorded and can't be reassigned.");

        var riderId = string.IsNullOrWhiteSpace(request.RiderId) ? null : request.RiderId.Trim();
        string? riderUserId = null;
        if (riderId is not null)
        {
            if (riderId == leg.RiderId) return Error.Conflict("That rider already has this trip.");
            var rider = await matcher.MayTakeWorkAsync(riderId, ct);
            if (rider is null) return Error.Conflict("That rider can't take work right now: they must be verified, online, cleared by due diligence and not blacklisted.");
            riderUserId = rider.UserId;
        }

        if (request.GoodsAlreadyPassed && (riderId is null || leg.PickedUpAtUtc is null))
            return Error.Validation("goodsAlreadyPassed needs a named rider and goods that were already collected.");

        var now = clock.GetUtcNow();
        var previousRiderId = leg.RiderId;
        var holderBefore = leg.GoodsWithRiderUserId;
        var previous = leg.Reassign(riderId, riderUserId, now, request.GoodsAlreadyPassed);
        if (!await legs.TrySaveChangesAsync(ct)) return Error.Conflict(DispatchMessages.ChangedConcurrently);

        await audit.RecordAsync(adminUserId, AuditActions.DeliveryTripReassigned, AuditSubjectTypes.DeliveryTrip, leg.Id,
            $"order {leg.OrderId}; from {previousRiderId ?? "none"} to {riderId ?? "next available rider"}" +
            $"{(request.GoodsAlreadyPassed ? "; goods already passed on, no code" : string.Empty)}; reason: {reason}", ct);

        if (previous is not null) await ReleaseAsync(leg, previous, ct);
        // The rider still holding the goods from an earlier change is done once the admin says they were passed on.
        if (holderBefore is not null && holderBefore != previous && leg.GoodsWithRiderUserId is null && holderBefore != riderUserId)
            await release.RemoveFromOrderAsync(leg, holderBefore, ct);
        if (riderUserId is not null)
        {
            await orders.AddRiderAsync(leg.OrderId, riderUserId, ct);
            await notifications.NotifyUserAsync(riderUserId, "Rider", "New trip assigned",
                $"Our team has assigned you a {LegDispatcher.Describe(leg.Kind)} from {leg.FromArea} to {leg.ToArea}. " +
                $"You'll earn {Money.Naira(leg.RiderPayMinor ?? 0)}." +
                (leg.NextHandover == HandoverStage.Transfer ? " Another rider has the goods: meet them and enter their 4-digit code." : string.Empty),
                link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
        }
        else
        {
            await dispatcher.TryOfferAsync(leg, now, previousRiderId is null ? null : new HashSet<string> { previousRiderId }, ct);
        }

        return DispatchMapper.ToAdmin(leg);
    }

    private async Task ReleaseAsync(DeliveryLeg leg, string previousRiderUserId, CancellationToken ct)
    {
        if (leg.GoodsWithRiderUserId == previousRiderUserId)
        {
            // They stay on the order until the goods have left their hands.
            await notifications.NotifyUserAsync(previousRiderUserId, "Rider", "Pass the goods to another rider",
                $"Our team is moving the {LegDispatcher.Describe(leg.Kind)} for order {leg.OrderId} to another rider. Keep the goods safe, " +
                "and read out the 4-digit code in your trips only when you hand them over.", link: new NotificationLink(leg.OrderId, leg.Id), ct: ct);
            return;
        }

        await release.RemoveFromOrderAsync(leg, previousRiderUserId, ct);
        await notifications.NotifyUserAsync(previousRiderUserId, "Rider", "Trip reassigned",
            $"Our team has moved the {LegDispatcher.Describe(leg.Kind)} for order {leg.OrderId} to another rider. Thanks for your help!", ct: ct);
    }
}

/// <summary>Takes riders off an order once they have nothing more to do with it.</summary>
public sealed class RiderRelease(IDeliveryLegRepository legs, IOrderWorkflow orders, INotificationPublisher notifications)
{
    /// <summary>The goods passed from one rider to another: the first is done, and the customer knows who has their things.</summary>
    public async Task AfterTransferAsync(DeliveryLeg leg, string fromRiderUserId, CancellationToken ct = default)
    {
        await RemoveFromOrderAsync(leg, fromRiderUserId, ct);
        var link = new NotificationLink(leg.OrderId, leg.Id);
        await notifications.NotifyUserAsync(fromRiderUserId, "Rider", "Goods passed on",
            $"The other rider now has the goods for order {leg.OrderId}. Thanks for your help!", ct: ct);
        if (await orders.FindForDispatchAsync(leg.OrderId, ct) is { } order)
            await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "A new rider has your order",
                $"\"{order.Title}\" was passed safely to another rider, who will finish the trip.", link: link, ct: ct);
    }

    /// <summary>Removes the rider unless they carry, or carried, another trip of this order.</summary>
    public async Task RemoveFromOrderAsync(DeliveryLeg leg, string riderUserId, CancellationToken ct = default)
    {
        var stillOnOrder = (await legs.ListForOrderAsync(leg.OrderId, ct))
            .Any(l => l.Id != leg.Id && l.RiderUserId == riderUserId && l.Status is LegStatus.Assigned or LegStatus.Completed);
        if (!stillOnOrder) await orders.RemoveRiderAsync(leg.OrderId, riderUserId, ct);
    }
}
