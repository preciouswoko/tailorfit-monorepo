using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>
/// Adds the pickup and drop-off addresses to the assigned rider's view of an active trip (T22a). The fabric run goes
/// from the customer to the tailor, the garment run from the tailor to the customer. Addresses are read when asked, never
/// copied onto the trip, and are left out once the trip is completed or cancelled. The rider sees names, addresses,
/// directions and phone numbers only: never measurements, notes or prices. The tailor's number is their shop phone when
/// they gave one, otherwise their account phone.
/// </summary>
public sealed class TripStops(IOrderWorkflow orders, ITailorDirectory tailors, IUserDirectory users)
{
    public async Task<RiderTripResponse> AddToAsync(RiderTripResponse trip, DeliveryLeg leg, CancellationToken ct = default)
    {
        if (leg.Status != LegStatus.Assigned) return trip;
        var addresses = await orders.FindStopAddressesAsync(leg.OrderId, ct);
        if (addresses is null) return trip;

        var tailor = await tailors.FindLocationAsync(addresses.TailorUserId, ct);
        var contacts = (await users.GetContactsAsync([addresses.CustomerUserId, addresses.TailorUserId], ct))
            .ToDictionary(c => c.UserId, StringComparer.Ordinal);

        var fabricRun = leg.Kind == LegKind.MaterialPickup;
        var customerAddress = fabricRun ? addresses.FabricPickup : addresses.Delivery;
        var (customerStage, tailorStage) = fabricRun ? (HandoverStage.Pickup, HandoverStage.Dropoff) : (HandoverStage.Dropoff, HandoverStage.Pickup);

        var customerStop = customerAddress is null ? null : CustomerStop(
            customerStage, customerAddress, contacts.GetValueOrDefault(addresses.CustomerUserId)?.FullName, PointFor(leg, customerStage));
        var tailorStop = tailor is null ? null : TailorStop(
            tailorStage, tailor, tailor.BusinessPhone ?? contacts.GetValueOrDefault(addresses.TailorUserId)?.PhoneNumber,
            PointFor(leg, tailorStage));

        var stops = new[] { customerStop, tailorStop }
            .OfType<RiderTripStopResponse>()
            .OrderBy(s => s.Stage == nameof(HandoverStage.Pickup) ? 0 : 1)
            .ToList();
        return trip with { Stops = stops };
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
