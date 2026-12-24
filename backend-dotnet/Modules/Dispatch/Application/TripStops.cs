using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// Adds the pickup and drop-off addresses to the assigned rider's view of an active trip (T22a). The fabric run goes
/// from the customer to the tailor, the garment run from the tailor to the customer; a remake return and a fabric return
/// (T29) go the other way, and a garment the customer couldn't take goes back to the tailor. Addresses are read when asked, never
/// copied onto the trip, and are left out once the trip is completed or cancelled. The rider sees names, addresses,
/// directions and phone numbers only: never measurements, notes or prices. The tailor's number is their shop phone when
/// they gave one, otherwise their account phone.
/// </summary>
public sealed class TripStops(IOrderWorkflow orders, ITailorDirectory tailors, IUserDirectory users, IRiderDirectory riders)
{
    public async Task<RiderTripResponse> AddToAsync(RiderTripResponse trip, DeliveryLeg leg, CancellationToken ct = default)
    {
        if (leg.Status != LegStatus.Assigned) return trip;
        var addresses = await orders.FindStopAddressesAsync(leg.OrderId, ct);
        if (addresses is null) return trip;

        var tailor = await tailors.FindLocationAsync(addresses.TailorUserId, ct);
        var contacts = (await users.GetContactsAsync([addresses.CustomerUserId, addresses.TailorUserId], ct))
            .ToDictionary(c => c.UserId, StringComparer.Ordinal);

        // The fabric runs (to the tailor, and back home after a cancellation) use the fabric address; every garment trip
        // uses the delivery address. Who is at each stage follows the trip, including a garment going back to the tailor.
        var fabricTrip = leg.Kind is LegKind.MaterialPickup or LegKind.FabricReturn;
        var customerAddress = fabricTrip ? addresses.FabricPickup : addresses.Delivery;
        var customerName = contacts.GetValueOrDefault(addresses.CustomerUserId)?.FullName;
        var tailorPhone = tailor?.BusinessPhone ?? contacts.GetValueOrDefault(addresses.TailorUserId)?.PhoneNumber;

        RiderTripStopResponse? StopAt(HandoverStage stage) => leg.CodeHolder(stage) == HandoverParty.Customer
            ? customerAddress is null ? null : CustomerStop(stage, customerAddress, customerName, PointFor(leg, stage))
            : tailor is null ? null : TailorStop(stage, tailor, tailorPhone, PointFor(leg, stage));

        var meet = leg.GoodsWithRiderUserId is { } holder ? await RiderStopAsync(leg, holder, ct) : null;
        var stops = new[] { StopAt(HandoverStage.Pickup), meet, StopAt(HandoverStage.Dropoff) }
            .OfType<RiderTripStopResponse>()
            .ToList();
        return trip with { Stops = stops };
    }

    /// <summary>
    /// Where to take the goods from the rider who has them: their last position while they share it, otherwise the
    /// pickup point. They have no fixed address, so the two agree a place by phone.
    /// </summary>
    private async Task<RiderTripStopResponse?> RiderStopAsync(DeliveryLeg leg, string holderUserId, CancellationToken ct)
    {
        var contact = await users.GetContactAsync(holderUserId, ct);
        var position = leg.GoodsWithRiderId is { } id ? await riders.FindPositionAsync(id, ct) : null;
        return new RiderTripStopResponse(
            nameof(HandoverStage.Transfer), nameof(HandoverParty.Rider),
            string.IsNullOrWhiteSpace(contact?.FullName) ? "Rider" : contact.FullName.Trim().Split(' ')[0],
            "Call the rider to agree where to meet", leg.FromArea, null, string.Empty, null, null, contact?.PhoneNumber,
            position?.Latitude ?? leg.FromLatitude, position?.Longitude ?? leg.FromLongitude);
    }

    private static (double Latitude, double Longitude) PointFor(DeliveryLeg leg, HandoverStage stage) =>
        stage == HandoverStage.Pickup ? (leg.FromLatitude, leg.FromLongitude) : (leg.ToLatitude, leg.ToLongitude);

    private static RiderTripStopResponse CustomerStop(
        HandoverStage stage, OrderStopAddress a, string? fullName, (double Latitude, double Longitude) at) => new(
        stage.ToString(), nameof(HandoverParty.Customer), string.IsNullOrWhiteSpace(fullName) ? "Customer" : fullName,
        a.Line, a.City, a.Region, a.CountryCode, a.PostalCode, a.Directions, a.PhoneNumber, at.Latitude, at.Longitude);

    private static RiderTripStopResponse TailorStop(
        HandoverStage stage, TailorLocation t, string? phoneNumber, (double Latitude, double Longitude) at) => new(
        stage.ToString(), nameof(HandoverParty.Tailor), t.BusinessName,
        t.AddressLine, t.City, t.Region, t.CountryCode, t.PostalCode, null, string.IsNullOrWhiteSpace(phoneNumber) ? null : phoneNumber,
        at.Latitude, at.Longitude);
}
