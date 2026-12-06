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
        leg.RiderPayMinor ?? 0, leg.Currency, leg.AssignedAtUtc ?? leg.CreatedAtUtc, leg.CompletedAtUtc, leg.CancelledAtUtc);

    public static AdminTripResponse ToAdmin(DeliveryLeg leg) => new(
        leg.Id, leg.OrderId, leg.Kind.ToString(), leg.Status.ToString(), leg.FromArea, leg.ToArea, leg.DistanceMeters,
        leg.FeeMinor, leg.RiderShareBps, leg.RiderPayMinor, leg.Currency, leg.RiderId, leg.RiderUserId,
        leg.CreatedAtUtc, leg.AssignedAtUtc, leg.CompletedAtUtc, leg.CancelledAtUtc, leg.NextSearchAtUtc,
        leg.Offers.OrderBy(o => o.OfferedAtUtc)
            .Select(o => new TripOfferSummary(o.Id, o.RiderId, o.Status.ToString(), o.OfferedAtUtc, o.ExpiresAtUtc, o.RespondedAtUtc))
            .ToList());
}
