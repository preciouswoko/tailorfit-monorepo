using System.Text.RegularExpressions;

namespace TailorFit.Modules.Orders.Domain;

/// <summary>Everything copied onto a new order. The application layer has already checked the design and measurements.</summary>
public sealed record OrderPlacement(
    string CustomerUserId,
    string TailorId,
    string TailorUserId,
    string? DesignId,
    string Title,
    long PriceMinor,
    string? MeasurementSetId,
    string? MeasurementVersionId,
    OrderAddress DeliveryAddress,
    OrderAddress? MaterialPickupAddress,
    string? Notes,
    OrderPricing Pricing,
    OrderCharges Charges,
    OrderDelivery? Delivery = null,
    string? CustomRequestId = null,
    string? CustomQuoteId = null,
    string? PreferredRiderId = null,
    DesignSpec? DesignSpec = null,
    IReadOnlyList<string>? DesignPhotoObjectKeys = null,
    HemLevel? TopHem = null,
    HemLevel? TrouserHem = null);

/// <summary>
/// A place a rider goes: the customer's delivery address or where their fabric is collected. The coordinates come from
/// the pin the customer drops in the app; delivery prices use the road route to them.
/// </summary>
public sealed partial record OrderAddress(
    string Line, string City, string? Region, string CountryCode, string? PostalCode, string PhoneNumber, string? Directions,
    double? Latitude = null, double? Longitude = null)
{
    public const int MaxLineLength = 200;
    public const int MaxCityLength = 100;
    public const int MaxRegionLength = 100;
    public const int MaxPostalCodeLength = 20;
    public const int MaxPhoneLength = 20;
    public const int MaxDirectionsLength = 300;

    /// <summary>A trimmed, upper-cased copy, or the first problem with it (named with <paramref name="label"/>).</summary>
    public static (OrderAddress? Address, string? Problem) Create(
        string label, string? line, string? city, string? region, string? countryCode, string? postalCode, string? phoneNumber, string? directions,
        double? latitude = null, double? longitude = null)
    {
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        var address = new OrderAddress(
            Clean(line) ?? string.Empty,
            Clean(city) ?? string.Empty,
            Clean(region),
            Clean(countryCode)?.ToUpperInvariant() ?? string.Empty,
            Clean(postalCode),
            Clean(phoneNumber)?.Replace(" ", string.Empty) ?? string.Empty,
            Clean(directions),
            latitude,
            longitude);

        string? problem =
            address.Line.Length is 0 or > MaxLineLength ? $"{label}.line is required (max {MaxLineLength} characters)."
            : address.City.Length is 0 or > MaxCityLength ? $"{label}.city is required (max {MaxCityLength} characters)."
            : address.Region?.Length > MaxRegionLength ? $"{label}.region is too long (max {MaxRegionLength} characters)."
            : !CountryCodePattern().IsMatch(address.CountryCode) ? $"{label}.countryCode must be a 2-letter country code."
            : address.PostalCode?.Length > MaxPostalCodeLength ? $"{label}.postalCode is too long (max {MaxPostalCodeLength} characters)."
            : !PhonePattern().IsMatch(address.PhoneNumber) ? $"{label}.phoneNumber must be in international format, like +2348012345678."
            : address.Directions?.Length > MaxDirectionsLength ? $"{label}.directions is too long (max {MaxDirectionsLength} characters)."
            : (latitude is null) != (longitude is null) ? $"{label}.latitude and {label}.longitude go together."
            : address.HasLocation && !(latitude is >= -90 and <= 90 && longitude is >= -180 and <= 180)
                ? $"{label}.latitude must be between -90 and 90 and {label}.longitude between -180 and 180."
            : null;
        return problem is null ? (address, null) : (null, problem);
    }

    public bool HasLocation => Latitude is not null && Longitude is not null;

    /// <summary>What replaces a street address, phone number or note when the account is deleted.</summary>
    public const string Removed = "[removed]";

    /// <summary>
    /// The same place without what identifies the person (T41b account deletion): the street, postal code, phone,
    /// directions and exact pin go; city, region and country stay for tax and reporting.
    /// </summary>
    public OrderAddress Anonymised() =>
        this with { Line = Removed, PostalCode = null, PhoneNumber = string.Empty, Directions = null, Latitude = null, Longitude = null };

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryCodePattern();

    [GeneratedRegex(@"^\+[1-9][0-9]{7,14}$")]
    private static partial Regex PhonePattern();
}

/// <summary>The pricing rules' values when the order was placed (T15a). Payments (T16) and dispatch (T20) read these.</summary>
public sealed record OrderPricing(
    int CommissionBps,
    int TailorShareBps,
    long RiderFeePerLegMinor,
    int RiderCommissionBps,
    int RiderShareBps,
    string CommissionRuleId,
    string RiderFeeRuleId,
    string RiderCommissionRuleId,
    DateTimeOffset ResolvedAtUtc,
    int ServiceFeeBps,
    string? ServiceFeeRuleId);

/// <summary>
/// What the customer pays, frozen when the order is placed. Every amount is tax-inclusive and its tax is the part
/// already inside it. <see cref="TotalMinor"/> is the checkout amount; <see cref="TaxMinor"/> is recorded separately in
/// the ledger. Later pricing or tax rule changes never alter it. <see cref="DiscountMinor"/> is what a voucher took off, as
/// a positive amount. The other lines stay at full price: TailorFit pays for its own codes, and a tailor's code comes out
/// of their share (<see cref="DiscountPaidByTailor"/>).
/// </summary>
public sealed record OrderCharges(
    long GarmentMinor,
    long GarmentTaxMinor,
    int DeliveryLegs,
    long DeliveryFeeMinor,
    long DeliveryTaxMinor,
    long ServiceFeeMinor,
    long ServiceFeeTaxMinor,
    long TotalMinor,
    long TaxMinor,
    string? TaxRuleId,
    string? TaxName,
    string TaxCountryCode,
    int TaxRateBps,
    long DeliveryExtrasMinor = 0,
    long DiscountMinor = 0,
    long DiscountTaxMinor = 0,
    string? VoucherId = null,
    string? VoucherCode = null,
    bool DiscountPaidByTailor = false)
{
    /// <summary>
    /// What the customer is told about <see cref="DeliveryExtrasMinor"/>: it's held, not charged, and refunded if unused.
    /// </summary>
    public const string ExtrasPolicy =
        "Held for any delivery extras, like rider waiting time or a detour. Whatever isn't used is refunded to you when your order is completed.";

    /// <summary>Throws when the parts don't add up: a snapshot that doesn't balance is a bug, not user input.</summary>
    public OrderCharges Checked()
    {
        if (DeliveryExtrasMinor < 0) throw new InvalidOperationException("The extras buffer can't be negative.");
        if (DiscountMinor < 0 || DiscountTaxMinor < 0 || DiscountTaxMinor > DiscountMinor)
            throw new InvalidOperationException("A discount and the tax inside it can't be negative.");
        if (GarmentMinor + DeliveryFeeMinor + ServiceFeeMinor + DeliveryExtrasMinor - DiscountMinor != TotalMinor)
            throw new InvalidOperationException("Charges don't add up to the total.");
        if (GarmentTaxMinor + DeliveryTaxMinor + ServiceFeeTaxMinor - DiscountTaxMinor != TaxMinor) throw new InvalidOperationException("Taxes don't add up.");
        if (TaxMinor < 0 || TaxMinor > TotalMinor) throw new InvalidOperationException("Tax must be part of the total.");
        return this;
    }
}

/// <summary>How the garment reaches the customer: a TailorFit rider, or the customer collects it from the tailor.</summary>
public enum DeliveryMethod
{
    Delivery,
    SelfPickup
}

/// <summary>
/// The delivery part of the checkout, frozen when the order is placed: the method, the road routes and every part of
/// each trip's fee, the tariff used and the tailor's location at the time. Trip fees are VAT-inclusive and add up to
/// <see cref="OrderCharges.DeliveryFeeMinor"/>. A self-pickup order has no trips. The rider's pay is not here: dispatch
/// fixes it when a rider accepts (T20), as the rider share of each trip's rider basis (the tariff fee), which stays the
/// same when the trip is free or discounted for the customer. PickupFreeTrip and DeliveryFreeTrip are Monthly or Grant
/// when that trip was one of the customer's free trips.
/// </summary>
public sealed record OrderDelivery(
    DeliveryMethod Method,
    bool Express,
    double TailorLatitude,
    double TailorLongitude,
    string? TariffId,
    string? FixedFeeRuleId,
    long DeliveryDistanceMeters,
    int DeliveryDurationSeconds,
    long DeliveryBaseMinor,
    long DeliveryDistanceFeeMinor,
    long DeliveryHandlingMinor,
    long DeliveryExpressMinor,
    long DeliveryLongDistanceMinor,
    bool HasMaterialPickupTrip,
    long PickupDistanceMeters,
    int PickupDurationSeconds,
    long PickupBaseMinor,
    long PickupDistanceFeeMinor,
    long PickupHandlingMinor,
    long PickupLongDistanceMinor,
    long PickupRiderBasisMinor = 0,
    long DeliveryRiderBasisMinor = 0,
    string? PickupFreeTrip = null,
    string? DeliveryFreeTrip = null)
{
    public long DeliveryTripMinor =>
        DeliveryBaseMinor + DeliveryDistanceFeeMinor + DeliveryHandlingMinor + DeliveryExpressMinor + DeliveryLongDistanceMinor;

    public long PickupTripMinor => PickupBaseMinor + PickupDistanceFeeMinor + PickupHandlingMinor + PickupLongDistanceMinor;

    public long TotalMinor => DeliveryTripMinor + PickupTripMinor;

    public int Trips => Method == DeliveryMethod.SelfPickup ? 0 : HasMaterialPickupTrip ? 2 : 1;

    /// <summary>The customer collects from the tailor: no trips, no fee.</summary>
    public static OrderDelivery SelfPickup(double tailorLatitude, double tailorLongitude) =>
        new(DeliveryMethod.SelfPickup, false, tailorLatitude, tailorLongitude, null, null, 0, 0, 0, 0, 0, 0, 0, false, 0, 0, 0, 0, 0, 0);
}
