using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Tailors.Contracts;

/// <summary>One ranked tailor match returned to a customer. Never includes street address or coordinates.</summary>
public sealed record TailorMatch(
    string TailorId,
    string BusinessName,
    string City,
    string CountryCode,
    string PriceBand,
    int LeadTimeDays,
    string? CoverPhotoUrl,
    double DistanceKm,
    double? AverageRating,
    int RatingCount,
    int CompletedOrders,
    double Score,
    bool MatchedCategory);

/// <summary>Paginated ranked tailor matches with the final search radius and whether widening occurred.</summary>
public sealed record TailorMatchResults(
    IReadOnlyList<TailorMatch> Items,
    int Page,
    int PageSize,
    int Total,
    double SearchedRadiusKm,
    bool Widened);

public sealed record TailorMatchingSettingsResponse(
    int DistanceWeight,
    int RatingWeight,
    int PriceWeight,
    int LeadTimeWeight,
    int StartRadiusKm,
    int MaxRadiusKm,
    int MinResults,
    int MaxLeadTimeDays,
    DateTimeOffset UpdatedAtUtc,
    string? UpdatedByUserId);

public sealed record SaveTailorMatchingSettingsRequest(
    int? DistanceWeight,
    int? RatingWeight,
    int? PriceWeight,
    int? LeadTimeWeight,
    int? StartRadiusKm,
    int? MaxRadiusKm,
    int? MinResults,
    int? MaxLeadTimeDays,
    string? Reason);

public sealed record TailorMatchQuery(
    double? Latitude,
    double? Longitude,
    string? Category,
    string? PriceBand,
    string? NeededBy,
    PageRequest Page);

/// <summary>Reusable custom-order tailor matching service (used by T30 endpoint and future T31 flows).</summary>
public interface ITailorMatchingService
{
    Task<Result<TailorMatchResults>> MatchAsync(TailorMatchQuery query, CancellationToken ct = default);
}
