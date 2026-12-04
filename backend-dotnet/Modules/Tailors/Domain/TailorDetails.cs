namespace TailorFit.Modules.Tailors.Domain;

/// <summary>Where a tailor works. <see cref="CountryCode"/> is ISO 3166-1 alpha-2 (TailorFit launches globally).</summary>
public sealed record TailorAddress(string Line, string City, string? Region, string CountryCode, string? PostalCode);

public sealed record GeoPoint(double Latitude, double Longitude)
{
    public bool IsValid => Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180;
}

/// <summary>The editable business details of a tailor profile, already trimmed. <see cref="Validate"/> lists what is wrong.</summary>
public sealed record TailorDetails(
    string BusinessName,
    string? Bio,
    TailorAddress Address,
    GeoPoint Location,
    PriceBand PriceBand,
    int LeadTimeDays,
    SocialHandles SocialHandles)
{
    public const int MaxBusinessNameLength = 120;
    public const int MaxBioLength = 2000;
    public const int MaxAddressFieldLength = 200;
    public const int MinLeadTimeDays = 1;
    public const int MaxLeadTimeDays = 120;

    /// <summary>Returns the first rule this violates, or null when the details are valid.</summary>
    public string? Validate()
    {
        if (BusinessName.Length is 0 or > MaxBusinessNameLength)
            return $"businessName is required and at most {MaxBusinessNameLength} characters.";
        if (Bio is { Length: > MaxBioLength })
            return $"bio is at most {MaxBioLength} characters.";
        if (Address.Line.Length is 0 or > MaxAddressFieldLength || Address.City.Length is 0 or > MaxAddressFieldLength)
            return $"address.line and address.city are required and at most {MaxAddressFieldLength} characters.";
        if (Address.Region is { Length: > MaxAddressFieldLength } || Address.PostalCode is { Length: > MaxAddressFieldLength })
            return $"address.region and address.postalCode are at most {MaxAddressFieldLength} characters.";
        if (Address.CountryCode.Length != 2 || !Address.CountryCode.All(char.IsAsciiLetterUpper))
            return "address.countryCode must be an ISO 3166-1 alpha-2 code such as NG or GB.";
        if (!Location.IsValid)
            return "latitude must be between -90 and 90 and longitude between -180 and 180.";
        if (LeadTimeDays is < MinLeadTimeDays or > MaxLeadTimeDays)
            return $"leadTimeDays must be between {MinLeadTimeDays} and {MaxLeadTimeDays}.";
        return SocialHandles.Validate();
    }
}
