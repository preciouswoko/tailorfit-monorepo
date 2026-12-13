namespace TailorFit.Modules.Tailors.Domain;

/// <summary>One tailor's aggregated design metrics used to score custom-order matches.</summary>
public sealed record TailorRatingAggregate(double? AverageRating, int RatingCount, int CompletedOrders);

/// <summary>Pure scoring input for one qualifying tailor candidate.</summary>
public sealed record TailorScoreInput(
    string TailorId,
    double DistanceKm,
    double SearchedRadiusKm,
    double? AverageRating,
    int RatingCount,
    PriceBand TailorPriceBand,
    PriceBand? PreferredPriceBand,
    int LeadTimeDays);

/// <summary>Pure domain scoring rules for T30 tailor matching (and future T31 custom design matching).</summary>
public static class TailorMatcher
{
    public const int MinimumRatingsForRealScore = 3;
    public const double NeutralStars = 3.5;

    /// <summary>
    /// Computes the rating-count-weighted average rating and summed counts across a tailor's designs.
    /// </summary>
    public static TailorRatingAggregate AggregateDesigns(
        IEnumerable<(double? AverageRating, int RatingCount, int CompletedOrders)> designs)
    {
        var totalRatings = 0;
        var totalCompleted = 0;
        var weightedSum = 0.0;

        foreach (var (avg, count, completed) in designs)
        {
            totalCompleted += completed;
            if (count > 0 && avg is { } rating)
            {
                totalRatings += count;
                weightedSum += rating * count;
            }
        }

        double? average = totalRatings > 0
            ? Math.Round(weightedSum / totalRatings, 2, MidpointRounding.AwayFromZero)
            : null;
        return new TailorRatingAggregate(average, totalRatings, totalCompleted);
    }

    /// <summary>
    /// Computes the weighted score (0 to 100) from distance, rating (with the 3-rating neutral rule),
    /// price band preference, and lead time.
    /// </summary>
    public static double ComputeScore(TailorScoreInput input, TailorMatchingSettings settings)
    {
        var totalWeight = settings.DistanceWeight + settings.RatingWeight + settings.PriceWeight + settings.LeadTimeWeight;
        if (totalWeight <= 0) return 0.0;

        var distancePart = input.SearchedRadiusKm > 0
            ? Math.Clamp(1.0 - (input.DistanceKm / input.SearchedRadiusKm), 0.0, 1.0)
            : 0.0;

        var starsForScore = input.RatingCount >= MinimumRatingsForRealScore && input.AverageRating is { } realStars
            ? realStars
            : NeutralStars;
        var ratingPart = Math.Clamp((starsForScore - 1.0) / 4.0, 0.0, 1.0);

        var pricePart = PriceBandScore(input.TailorPriceBand, input.PreferredPriceBand);

        var leadPart = settings.MaxLeadTimeDays > 0
            ? Math.Clamp(1.0 - ((double)input.LeadTimeDays / settings.MaxLeadTimeDays), 0.0, 1.0)
            : 0.0;

        var weighted = (settings.DistanceWeight * distancePart)
            + (settings.RatingWeight * ratingPart)
            + (settings.PriceWeight * pricePart)
            + (settings.LeadTimeWeight * leadPart);

        var score = 100.0 * weighted / totalWeight;
        return Math.Round(Math.Clamp(score, 0.0, 100.0), 2, MidpointRounding.AwayFromZero);
    }

    public static double PriceBandScore(PriceBand tailorBand, PriceBand? preferredBand)
    {
        if (preferredBand is null) return 1.0;
        var diff = Math.Abs((int)tailorBand - (int)preferredBand.Value);
        return diff switch
        {
            0 => 1.0,
            1 => 0.5,
            _ => 0.0,
        };
    }

    public static double RoundDistanceKm(double distanceKm) =>
        Math.Round(Math.Max(0.0, distanceKm), 1, MidpointRounding.AwayFromZero);
}
