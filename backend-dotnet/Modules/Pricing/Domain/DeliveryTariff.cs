namespace TailorFit.Modules.Pricing.Domain;

/// <summary>
/// How deliveries are priced in a place, from <see cref="EffectiveFromUtc"/>: what the customer pays per trip
/// (base + km × rate + handling + express + long-distance surcharge, VAT-inclusive), plus a refundable extras buffer
/// per order. The rider earns their share of each trip fee (the rider commission rule, 90/10 by default), paid when
/// that trip is completed. A tariff is global, for a country, or for a city in a country; the most specific one in
/// force wins. Tariffs are never edited: a change is a new tariff. Orders copy the fees when placed, so later tariffs
/// never change them.
/// </summary>
public sealed class DeliveryTariff
{
    public const int MaxCityLength = 100;
    public const long MaxAmountMinor = 100_000_000;   // 1,000,000.00 in major units: anything above is a typo
    public const int MaxLongDistanceKm = 2_000;

    private DeliveryTariff() { }

    public string Id { get; private set; } = $"DLV-{Guid.NewGuid():N}"[..16].ToUpperInvariant();

    /// <summary>ISO 3166-1 alpha-2 country, or null for the global tariff.</summary>
    public string? CountryCode { get; private set; }

    /// <summary>A city (zone) within <see cref="CountryCode"/>, or null for the whole country.</summary>
    public string? City { get; private set; }

    /// <summary>Upper-cased <see cref="City"/>, for matching addresses whatever their casing.</summary>
    public string? CityKey { get; private set; }

    public string Currency { get; private set; } = PricingRule.DefaultCurrency;

    /// <summary>B: charged on every trip.</summary>
    public long BaseFeeMinor { get; private set; }

    /// <summary>R: per kilometre of road distance.</summary>
    public long PerKmMinor { get; private set; }

    /// <summary>S: a handling or service surcharge on every trip.</summary>
    public long HandlingFeeMinor { get; private set; }

    /// <summary>E: added to the garment delivery when the customer chooses express.</summary>
    public long ExpressFeeMinor { get; private set; }

    /// <summary>Trips longer than this many kilometres add <see cref="LongDistanceFeeMinor"/>; null means no surcharge.</summary>
    public int? LongDistanceFromKm { get; private set; }

    public long LongDistanceFeeMinor { get; private set; }

    /// <summary>
    /// Held once per delivered order for extras the rider may need (waiting, a detour). It isn't a fee: whatever isn't
    /// used is refunded to the customer when the order completes.
    /// </summary>
    public long ExtrasBufferMinor { get; private set; }

    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public string Reason { get; private set; } = string.Empty;
    public string CreatedByUserId { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset? RetiredAtUtc { get; private set; }
    public string? RetiredByUserId { get; private set; }
    public string? RetiredReason { get; private set; }

    public bool IsRetired => RetiredAtUtc is not null;

    public string Scope => City is not null ? "City" : CountryCode is not null ? "Country" : "Global";

    public bool AppliesAt(DateTimeOffset at) => EffectiveFromUtc <= at && (RetiredAtUtc is null || RetiredAtUtc > at);

    public static DeliveryTariff Create(DeliveryTariffDraft draft, string createdByUserId, DateTimeOffset now)
    {
        var problem = draft.Validate();
        if (problem is not null) throw new ArgumentException(problem, nameof(draft));
        var city = string.IsNullOrWhiteSpace(draft.City) ? null : draft.City.Trim();
        return new DeliveryTariff
        {
            CountryCode = string.IsNullOrWhiteSpace(draft.CountryCode) ? null : draft.CountryCode.Trim().ToUpperInvariant(),
            City = city,
            CityKey = KeyOf(city),
            Currency = draft.Currency.Trim().ToUpperInvariant(),
            BaseFeeMinor = draft.BaseFeeMinor,
            PerKmMinor = draft.PerKmMinor,
            HandlingFeeMinor = draft.HandlingFeeMinor,
            ExpressFeeMinor = draft.ExpressFeeMinor,
            LongDistanceFromKm = draft.LongDistanceFromKm,
            LongDistanceFeeMinor = draft.LongDistanceFromKm is null ? 0 : draft.LongDistanceFeeMinor,
            ExtrasBufferMinor = draft.ExtrasBufferMinor,
            EffectiveFromUtc = draft.EffectiveFromUtc,
            Reason = draft.Reason.Trim(),
            CreatedByUserId = createdByUserId,
            CreatedAtUtc = now
        };
    }

    /// <summary>Stops the tariff applying from <paramref name="now"/>. The global tariff is replaced, never retired.</summary>
    public void Retire(string byUserId, string reason, DateTimeOffset now)
    {
        if (CountryCode is null) throw new InvalidOperationException("The global tariff is replaced by a newer one, not retired.");
        if (IsRetired) throw new InvalidOperationException("Tariff is already retired.");
        if (!PricingRuleDraft.IsValidReason(reason)) throw new ArgumentException("A reason is required.", nameof(reason));
        RetiredAtUtc = now;
        RetiredByUserId = byUserId;
        RetiredReason = reason.Trim();
    }

    /// <summary>
    /// The tariff for a place at a moment: a city tariff beats a country tariff, which beats the global one; within the
    /// same level the latest effective wins. Only tariffs in <paramref name="currency"/> count. Null when none applies.
    /// </summary>
    public static DeliveryTariff? Resolve(IEnumerable<DeliveryTariff> tariffs, string countryCode, string? city, string currency, DateTimeOffset at)
    {
        var country = countryCode.Trim().ToUpperInvariant();
        var cityKey = KeyOf(city);
        return tariffs
            .Where(t => t.AppliesAt(at) && t.Currency == currency)
            .Where(t => t.CountryCode is null || (t.CountryCode == country && (t.CityKey is null || t.CityKey == cityKey)))
            .OrderByDescending(t => t.CityKey is not null ? 2 : t.CountryCode is not null ? 1 : 0)
            .ThenByDescending(t => t.EffectiveFromUtc)
            .ThenByDescending(t => t.CreatedAtUtc)
            .FirstOrDefault();
    }

    public static string? KeyOf(string? city) => string.IsNullOrWhiteSpace(city) ? null : city.Trim().ToUpperInvariant();
}

/// <summary>A proposed tariff, before it is saved.</summary>
public sealed record DeliveryTariffDraft(
    string? CountryCode,
    string? City,
    string Currency,
    long BaseFeeMinor,
    long PerKmMinor,
    long HandlingFeeMinor,
    long ExpressFeeMinor,
    int? LongDistanceFromKm,
    long LongDistanceFeeMinor,
    long ExtrasBufferMinor,
    DateTimeOffset EffectiveFromUtc,
    string Reason)
{
    public string? Validate()
    {
        var country = CountryCode?.Trim();
        if (!string.IsNullOrEmpty(country) && (country.Length != 2 || !country.All(char.IsAsciiLetter)))
            return "countryCode must be a 2-letter country code, or empty for the global tariff.";
        if (!string.IsNullOrWhiteSpace(City) && string.IsNullOrEmpty(country))
            return "A city tariff needs its countryCode.";
        if (City?.Trim().Length > DeliveryTariff.MaxCityLength)
            return $"city is at most {DeliveryTariff.MaxCityLength} characters.";
        if (Currency is null || Currency.Trim().Length != 3 || !Currency.Trim().All(char.IsAsciiLetter))
            return "currency must be a 3-letter currency code such as NGN.";

        (string Name, long Value)[] amounts =
        [
            ("baseFeeMinor", BaseFeeMinor),
            ("perKmMinor", PerKmMinor),
            ("handlingFeeMinor", HandlingFeeMinor),
            ("expressFeeMinor", ExpressFeeMinor),
            ("longDistanceFeeMinor", LongDistanceFeeMinor),
            ("extrasBufferMinor", ExtrasBufferMinor)
        ];
        foreach (var (name, value) in amounts)
            if (value is < 0 or > DeliveryTariff.MaxAmountMinor)
                return $"{name} must be between 0 and {DeliveryTariff.MaxAmountMinor}.";

        if (LongDistanceFromKm is < 1 or > DeliveryTariff.MaxLongDistanceKm)
            return $"longDistanceFromKm must be between 1 and {DeliveryTariff.MaxLongDistanceKm}, or empty for no surcharge.";
        if (BaseFeeMinor + PerKmMinor + HandlingFeeMinor == 0)
            return "Set a base fee, a per-km rate or a handling fee; a tariff that charges nothing is almost certainly a mistake.";
        if (!PricingRuleDraft.IsValidReason(Reason))
            return $"reason is required and at most {PricingRule.MaxReasonLength} characters.";
        return null;
    }
}
