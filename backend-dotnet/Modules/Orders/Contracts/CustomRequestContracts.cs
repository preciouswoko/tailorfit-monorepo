using TailorFit.Modules.DesignIdeas.Contracts;

namespace TailorFit.Modules.Orders.Contracts;

public record CreateCustomRequestRequest(
    string? Title,
    string? Description,
    string? Category,
    bool HasMaterial,
    DateOnly? NeededBy,
    double? Latitude,
    double? Longitude,
    string? City,
    string? CountryCode,
    string? DesignIdeaId = null);

public record CustomRequestPhotoUploadRequest(string? ContentType);

public record CustomRequestPhotoUploadResponse(string PhotoId, string UploadUrl);

public record CustomRequestPhotoResponse(string PhotoId, string? Url, DateTimeOffset CreatedAtUtc);

public record SubmitCustomQuoteRequest(
    string? Description,
    int? TurnaroundDays,
    long? PriceMinor);

public record CustomRequestQuoteResponse(
    string QuoteId,
    string RequestId,
    string TailorId,
    string TailorBusinessName,
    string TailorCity,
    string? TailorCoverPhotoUrl,
    double? TailorAverageRating,
    int TailorRatingCount,
    int TailorCompletedOrders,
    double? DistanceKm,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    string Description,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record CustomRequestSummaryResponse(
    string RequestId,
    string Title,
    string? Category,
    bool HasMaterial,
    string City,
    string CountryCode,
    DateOnly? NeededBy,
    string Status,
    string? CoverPhotoUrl,
    int QuoteCount,
    int MatchedTailorCount,
    string? SelectedQuoteId,
    string? OrderId,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record CustomRequestDetailResponse(
    string RequestId,
    string Title,
    string Description,
    string? Category,
    bool HasMaterial,
    string City,
    string CountryCode,
    DateOnly? NeededBy,
    string Status,
    int MatchedTailorCount,
    string? SelectedQuoteId,
    string? OrderId,
    double? DistanceKm,
    IReadOnlyList<CustomRequestPhotoResponse> Photos,
    IReadOnlyList<CustomRequestQuoteResponse> Quotes,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset? PublishedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DesignSpecResponse? DesignSpec = null);

public record TailorCustomRequestItemResponse(
    string RequestId,
    string Title,
    string Description,
    string? Category,
    bool HasMaterial,
    string City,
    string CountryCode,
    double DistanceKm,
    DateOnly? NeededBy,
    string Status,
    string? CoverPhotoUrl,
    int PhotoCount,
    bool HasQuoted,
    CustomRequestQuoteResponse? MyQuote,
    DateTimeOffset? ExpiresAtUtc,
    DateTimeOffset PublishedAtUtc);

public record PublishCustomRequestResponse(
    CustomRequestDetailResponse Request,
    double SearchedRadiusKm,
    bool Widened);
