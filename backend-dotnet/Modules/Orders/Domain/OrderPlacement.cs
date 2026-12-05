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
    OrderPricing Pricing);

/// <summary>A place a rider goes: the customer's delivery address or where their fabric is collected.</summary>
public sealed partial record OrderAddress(
    string Line, string City, string? Region, string CountryCode, string? PostalCode, string PhoneNumber, string? Directions)
{
    public const int MaxLineLength = 200;
    public const int MaxCityLength = 100;
    public const int MaxRegionLength = 100;
    public const int MaxPostalCodeLength = 20;
    public const int MaxPhoneLength = 20;
    public const int MaxDirectionsLength = 300;

    /// <summary>A trimmed, upper-cased copy, or the first problem with it (named with <paramref name="label"/>).</summary>
    public static (OrderAddress? Address, string? Problem) Create(
        string label, string? line, string? city, string? region, string? countryCode, string? postalCode, string? phoneNumber, string? directions)
    {
        static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

        var address = new OrderAddress(
            Clean(line) ?? string.Empty,
            Clean(city) ?? string.Empty,
            Clean(region),
            Clean(countryCode)?.ToUpperInvariant() ?? string.Empty,
            Clean(postalCode),
            Clean(phoneNumber)?.Replace(" ", string.Empty) ?? string.Empty,
            Clean(directions));

        string? problem =
            address.Line.Length is 0 or > MaxLineLength ? $"{label}.line is required (max {MaxLineLength} characters)."
            : address.City.Length is 0 or > MaxCityLength ? $"{label}.city is required (max {MaxCityLength} characters)."
            : address.Region?.Length > MaxRegionLength ? $"{label}.region is too long (max {MaxRegionLength} characters)."
            : !CountryCodePattern().IsMatch(address.CountryCode) ? $"{label}.countryCode must be a 2-letter country code."
            : address.PostalCode?.Length > MaxPostalCodeLength ? $"{label}.postalCode is too long (max {MaxPostalCodeLength} characters)."
            : !PhonePattern().IsMatch(address.PhoneNumber) ? $"{label}.phoneNumber must be in international format, like +2348012345678."
            : address.Directions?.Length > MaxDirectionsLength ? $"{label}.directions is too long (max {MaxDirectionsLength} characters)."
            : null;
        return problem is null ? (address, null) : (null, problem);
    }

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
    DateTimeOffset ResolvedAtUtc);
