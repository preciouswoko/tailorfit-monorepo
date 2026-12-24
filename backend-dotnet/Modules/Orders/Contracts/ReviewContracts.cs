namespace TailorFit.Modules.Orders.Contracts;

public record CreateOrUpdateReviewRequest(
    int Rating,
    string Condition,
    string? Comment = null);

public record ReviewPhotoUploadRequest(string ContentType);

public record ReviewPhotoUploadResponse(
    string PhotoId,
    string ObjectKey,
    string UploadUrl,
    int ExpiresInSeconds);

public record ReviewPhotoResponse(
    string PhotoId,
    string? Url,
    DateTimeOffset UploadedAtUtc);

/// <summary><paramref name="OrderId"/> is set only when the customer reads their own review.</summary>
public record DesignReviewResponse(
    string ReviewId,
    string? OrderId,
    string? DesignId,
    string TailorId,
    string CustomerName,
    int Rating,
    string Condition,
    string? Comment,
    string Status,
    IReadOnlyList<ReviewPhotoResponse> Photos,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record DesignReviewsPageResponse(
    double? AverageRating,
    int ReviewCount,
    IReadOnlyList<DesignReviewResponse> Items,
    int Page,
    int PageSize,
    int Total);

public record AdminReviewResponse(
    string ReviewId,
    string OrderId,
    string OrderTitle,
    string? DesignId,
    string TailorId,
    string CustomerUserId,
    string CustomerName,
    string? CustomerEmail,
    int Rating,
    string Condition,
    string? Comment,
    string Status,
    string? AdminModerationNote,
    string? ModeratedByUserId,
    DateTimeOffset? ModeratedAtUtc,
    IReadOnlyList<ReviewPhotoResponse> Photos,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record ModerateReviewRequest(
    string Status,
    string? ModerationNote = null);
