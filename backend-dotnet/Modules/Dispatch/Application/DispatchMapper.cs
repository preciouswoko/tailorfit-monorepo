using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;

namespace TailorFit.Modules.Dispatch.Application;

public static class DispatchMapper
{
    public static RiderTripOfferResponse ToOffer(DeliveryLeg leg, LegOffer offer) => new(
        offer.Id, leg.Id, leg.OrderId, leg.Kind.ToString(), leg.FromArea, leg.ToArea, leg.DistanceMeters,
        leg.ExpectedRiderPayMinor, leg.Currency, offer.OfferedAtUtc, offer.ExpiresAtUtc);

    public static RiderTripResponse ToRiderTrip(DeliveryLeg leg) => new(
        leg.Id, leg.OrderId, leg.Kind.ToString(), leg.Status.ToString(), leg.FromArea, leg.ToArea, leg.DistanceMeters,
        leg.RiderPayMinor ?? 0, leg.Currency, leg.AssignedAtUtc ?? leg.CreatedAtUtc, leg.CompletedAtUtc, leg.CancelledAtUtc,
        leg.NextHandover?.ToString(), leg.PickedUpAtUtc, leg.DroppedOffAtUtc, leg.HandoverLockedUntilUtc);

    /// <summary>FindingRider, HeadingToPickup, HeadingToDropoff, HandedOver (waiting for the order to catch up), Completed or Cancelled.</summary>
    public static string StageOf(DeliveryLeg leg) => leg.Status switch
    {
        LegStatus.Searching when leg.AwaitingCustomer => "AwaitingCustomer",
        LegStatus.Searching or LegStatus.Offered => "FindingRider",
        LegStatus.Assigned when leg.PickedUpAtUtc is null => "HeadingToPickup",
        LegStatus.Assigned when leg.DroppedOffAtUtc is null => "HeadingToDropoff",
        LegStatus.Assigned => "HandedOver",
        LegStatus.Completed => "Completed",
        _ => "Cancelled"
    };

    /// <summary>Everything about a trip for operations, with short-lived links to the handover photos when storage is given.</summary>
    public static AdminTripResponse ToAdmin(DeliveryLeg leg) => ToAdmin(leg, null);

    public static AdminTripResponse ToAdmin(DeliveryLeg leg, IObjectStorage? storage) => new(
        leg.Id, leg.OrderId, leg.Kind.ToString(), leg.Status.ToString(), leg.FromArea, leg.ToArea, leg.DistanceMeters,
        leg.FeeMinor, leg.RiderShareBps, leg.RiderPayMinor, leg.Currency, leg.RiderId, leg.RiderUserId,
        leg.CreatedAtUtc, leg.AssignedAtUtc, leg.CompletedAtUtc, leg.CancelledAtUtc, leg.NextSearchAtUtc,
        leg.Offers.OrderBy(o => o.OfferedAtUtc)
            .Select(o => new TripOfferSummary(o.Id, o.RiderId, o.Status.ToString(), o.OfferedAtUtc, o.ExpiresAtUtc, o.RespondedAtUtc))
            .ToList(),
        leg.PickedUpAtUtc, leg.HandoverLockedUntilUtc,
        leg.Handovers.OrderBy(h => h.RecordedAtUtc)
            .Select(h => new HandoverResponse(
                h.Stage.ToString(), h.RecordedAtUtc, h.PhotoObjectKey is { } key ? storage?.CreatePresignedGetUrl(key) : null,
                h.RiderUserId, h.FromRiderUserId))
            .ToList(),
        leg.GoodsWithRiderUserId);
}
