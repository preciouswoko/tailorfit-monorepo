namespace TailorFit.Modules.Tailors.Domain;

/// <summary>
/// Weights and radius bounds for custom-order tailor matching (T30). Singleton row; defaults apply until an admin
/// saves changes.
/// </summary>
public sealed class TailorMatchingSettings
{
    public const string SingletonId = "default";
    public const int DefaultDistanceWeight = 40;
    public const int DefaultRatingWeight = 30;
    public const int DefaultPriceWeight = 15;
    public const int DefaultLeadTimeWeight = 15;
    public const int DefaultStartRadiusKm = 10;
    public const int DefaultMaxRadiusKm = 80;
    public const int DefaultMinResults = 5;
    public const int DefaultMaxLeadTimeDays = 60;

    public const int MinWeight = 0;
    public const int MaxWeight = 100;
    public const int MinStartRadiusKm = 1;
    public const int MaxStartRadiusKm = 50;
    public const int MaxAllowedRadiusKm = 500;
    public const int MinResultsFloor = 1;
    public const int MaxResultsCeiling = 50;
    public const int MinLeadTimeDays = 7;
    public const int MaxLeadTimeDaysCeiling = 365;
    public const int MaxReasonLength = 500;

    private TailorMatchingSettings() { }

    public string Id { get; private set; } = SingletonId;
    public int DistanceWeight { get; private set; } = DefaultDistanceWeight;
    public int RatingWeight { get; private set; } = DefaultRatingWeight;
    public int PriceWeight { get; private set; } = DefaultPriceWeight;
    public int LeadTimeWeight { get; private set; } = DefaultLeadTimeWeight;
    public int StartRadiusKm { get; private set; } = DefaultStartRadiusKm;
    public int MaxRadiusKm { get; private set; } = DefaultMaxRadiusKm;
    public int MinResults { get; private set; } = DefaultMinResults;
    public int MaxLeadTimeDays { get; private set; } = DefaultMaxLeadTimeDays;
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public string? UpdatedByUserId { get; private set; }

    public static TailorMatchingSettings Default(DateTimeOffset now) => new() { UpdatedAtUtc = now };

    public static string? Validate(
        int distanceWeight,
        int ratingWeight,
        int priceWeight,
        int leadTimeWeight,
        int startRadiusKm,
        int maxRadiusKm,
        int minResults,
        int maxLeadTimeDays,
        string? reason)
    {
        if (distanceWeight is < MinWeight or > MaxWeight)
            return $"distanceWeight must be between {MinWeight} and {MaxWeight}.";
        if (ratingWeight is < MinWeight or > MaxWeight)
            return $"ratingWeight must be between {MinWeight} and {MaxWeight}.";
        if (priceWeight is < MinWeight or > MaxWeight)
            return $"priceWeight must be between {MinWeight} and {MaxWeight}.";
        if (leadTimeWeight is < MinWeight or > MaxWeight)
            return $"leadTimeWeight must be between {MinWeight} and {MaxWeight}.";
        if (distanceWeight + ratingWeight + priceWeight + leadTimeWeight <= 0)
            return "At least one weight must be above 0.";
        if (startRadiusKm is < MinStartRadiusKm or > MaxStartRadiusKm)
            return $"startRadiusKm must be between {MinStartRadiusKm} and {MaxStartRadiusKm}.";
        if (maxRadiusKm < startRadiusKm || maxRadiusKm > MaxAllowedRadiusKm)
            return $"maxRadiusKm must be between {startRadiusKm} and {MaxAllowedRadiusKm}.";
        if (minResults is < MinResultsFloor or > MaxResultsCeiling)
            return $"minResults must be between {MinResultsFloor} and {MaxResultsCeiling}.";
        if (maxLeadTimeDays is < MinLeadTimeDays or > MaxLeadTimeDaysCeiling)
            return $"maxLeadTimeDays must be between {MinLeadTimeDays} and {MaxLeadTimeDaysCeiling}.";
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > MaxReasonLength)
            return $"reason is required and at most {MaxReasonLength} characters.";
        return null;
    }

    public void Change(
        int distanceWeight,
        int ratingWeight,
        int priceWeight,
        int leadTimeWeight,
        int startRadiusKm,
        int maxRadiusKm,
        int minResults,
        int maxLeadTimeDays,
        string adminUserId,
        DateTimeOffset now)
    {
        DistanceWeight = distanceWeight;
        RatingWeight = ratingWeight;
        PriceWeight = priceWeight;
        LeadTimeWeight = leadTimeWeight;
        StartRadiusKm = startRadiusKm;
        MaxRadiusKm = maxRadiusKm;
        MinResults = minResults;
        MaxLeadTimeDays = maxLeadTimeDays;
        UpdatedByUserId = adminUserId;
        UpdatedAtUtc = now;
    }
}
