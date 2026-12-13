using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Unit;

/// <summary>Pure domain unit tests for T30 tailor matching scoring, rating aggregation, and settings validation.</summary>
public class TailorMatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void ComputeScore_combines_weighted_components_into_0_to_100()
    {
        var settings = TailorMatchingSettings.Default(Now); // 40 / 30 / 15 / 15, maxLead = 60

        // Perfect distance (0 km), 5-star with >=3 ratings, exact price band, 0 lead time -> 100
        var perfect = TailorMatcher.ComputeScore(
            new TailorScoreInput("TLR-1", 0.0, 10.0, 5.0, 5, PriceBand.Standard, PriceBand.Standard, 0),
            settings);
        Assert.Equal(100.0, perfect);

        // Known mid values:
        // distance = 1 - 5/10 = 0.5 (40% -> 20)
        // rating = (4.0 - 1) / 4 = 0.75 (30% -> 22.5)
        // price = 1 band away = 0.5 (15% -> 7.5)
        // lead = 1 - 30/60 = 0.5 (15% -> 7.5)
        // total = 57.5
        var mid = TailorMatcher.ComputeScore(
            new TailorScoreInput("TLR-2", 5.0, 10.0, 4.0, 10, PriceBand.Premium, PriceBand.Standard, 30),
            settings);
        Assert.Equal(57.5, mid);
    }

    [Fact]
    public void Fewer_than_three_ratings_uses_neutral_3_5_stars_for_scoring()
    {
        var settings = TailorMatchingSettings.Default(Now);
        settings.Change(0, 100, 0, 0, 10, 80, 5, 60, "admin", Now);

        // One 5-star review (< 3 ratings) scores as 3.5 stars -> (3.5 - 1) / 4 * 100 = 62.5
        var newbieFiveStar = TailorMatcher.ComputeScore(
            new TailorScoreInput("TLR-NEW", 1.0, 10.0, 5.0, 1, PriceBand.Standard, null, 7),
            settings);
        var unrated = TailorMatcher.ComputeScore(
            new TailorScoreInput("TLR-ZERO", 1.0, 10.0, null, 0, PriceBand.Standard, null, 7),
            settings);
        // Established tailor with 3 ratings at 4.5 stars -> (4.5 - 1) / 4 * 100 = 87.5
        var established = TailorMatcher.ComputeScore(
            new TailorScoreInput("TLR-EST", 1.0, 10.0, 4.5, 3, PriceBand.Standard, null, 7),
            settings);

        Assert.Equal(62.5, newbieFiveStar);
        Assert.Equal(62.5, unrated);
        Assert.Equal(87.5, established);
        Assert.True(established > newbieFiveStar);
    }

    [Fact]
    public void PriceBandScore_handles_null_exact_one_away_and_two_away()
    {
        Assert.Equal(1.0, TailorMatcher.PriceBandScore(PriceBand.Budget, null));
        Assert.Equal(1.0, TailorMatcher.PriceBandScore(PriceBand.Premium, null));
        Assert.Equal(1.0, TailorMatcher.PriceBandScore(PriceBand.Standard, PriceBand.Standard));
        Assert.Equal(0.5, TailorMatcher.PriceBandScore(PriceBand.Budget, PriceBand.Standard));
        Assert.Equal(0.5, TailorMatcher.PriceBandScore(PriceBand.Premium, PriceBand.Standard));
        Assert.Equal(0.0, TailorMatcher.PriceBandScore(PriceBand.Budget, PriceBand.Premium));
        Assert.Equal(0.0, TailorMatcher.PriceBandScore(PriceBand.Premium, PriceBand.Budget));
    }

    [Fact]
    public void Lead_time_part_floors_at_zero_when_above_maxLeadTimeDays()
    {
        var settings = TailorMatchingSettings.Default(Now);
        settings.Change(0, 0, 0, 100, 10, 80, 5, 30, "admin", Now);

        var slow = TailorMatcher.ComputeScore(
            new TailorScoreInput("TLR-SLOW", 2.0, 10.0, null, 0, PriceBand.Standard, null, 90),
            settings);

        Assert.Equal(0.0, slow);
    }

    [Fact]
    public void AggregateDesigns_computes_rating_count_weighted_average_and_sums()
    {
        var agg = TailorMatcher.AggregateDesigns([
            (5.0, 4, 10),
            (3.0, 1, 2),
            (null, 0, 3),
        ]);

        // (5*4 + 3*1) / 5 = 23 / 5 = 4.6
        Assert.Equal(4.6, agg.AverageRating);
        Assert.Equal(5, agg.RatingCount);
        Assert.Equal(15, agg.CompletedOrders);

        var empty = TailorMatcher.AggregateDesigns([(null, 0, 0)]);
        Assert.Null(empty.AverageRating);
        Assert.Equal(0, empty.RatingCount);
        Assert.Equal(0, empty.CompletedOrders);
    }

    [Fact]
    public void Settings_validate_bounds_weights_radii_and_reason()
    {
        Assert.Null(TailorMatchingSettings.Validate(40, 30, 15, 15, 10, 80, 5, 60, "Initial tuning"));
        Assert.NotNull(TailorMatchingSettings.Validate(0, 0, 0, 0, 10, 80, 5, 60, "All zero"));
        Assert.NotNull(TailorMatchingSettings.Validate(-1, 30, 15, 15, 10, 80, 5, 60, "Neg weight"));
        Assert.NotNull(TailorMatchingSettings.Validate(101, 30, 15, 15, 10, 80, 5, 60, "Over weight"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 0, 80, 5, 60, "Start radius 0"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 30, 20, 5, 60, "Max < start"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 10, 501, 5, 60, "Max > 500"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 10, 80, 0, 60, "MinResults 0"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 10, 80, 5, 6, "MaxLead < 7"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 10, 80, 5, 366, "MaxLead > 365"));
        Assert.NotNull(TailorMatchingSettings.Validate(40, 30, 15, 15, 10, 80, 5, 60, "  "));
    }

    [Fact]
    public void GeoDistance_computes_haversine_and_bounding_box()
    {
        var km = GeoDistance.DistanceKm(6.45, 3.39, 6.45, 3.39);
        Assert.Equal(0.0, km);

        // ~11.1 km north of (6.45, 3.39)
        var northKm = GeoDistance.DistanceKm(6.45, 3.39, 6.55, 3.39);
        Assert.InRange(northKm, 10.5, 11.7);

        var box = GeoDistance.BoundingBox(6.45, 3.39, 10);
        Assert.True(box.MinLatitude < 6.45 && box.MaxLatitude > 6.45);
        Assert.True(box.MinLongitude < 3.39 && box.MaxLongitude > 3.39);
    }
}
