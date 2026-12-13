namespace TailorFit.Modules.Notification.Contracts;

public record ContentUploadUrlRequest(string? ContentType);

public record ContentUploadUrlResponse(string ObjectKey, string UploadUrl);

public record OnboardingSlideResponse(
    string SlideId,
    string? ImageUrl,
    string? ImageObjectKey,
    string? Badge,
    string? Title,
    string? Description,
    int SortOrder,
    bool IsActive,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record SaveOnboardingSlideRequest(
    string? ImageObjectKey,
    string? Badge,
    string? Title,
    string? Description,
    int SortOrder = 0,
    bool IsActive = true);

public record PopupCampaignResponse(
    string PopupId,
    string Name,
    string? ImageUrl,
    string? ImageObjectKey,
    string TargetAudience,
    IReadOnlyList<string> TargetUserIds,
    string? Title,
    string? Body,
    string? CtaLabel,
    string? CtaRoute,
    DateTimeOffset? StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    bool IsActive,
    int DismissalCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);

public record SavePopupCampaignRequest(
    string? Name,
    string? ImageObjectKey,
    string? TargetAudience,
    IReadOnlyList<string>? TargetUserIds,
    string? Title,
    string? Body,
    string? CtaLabel,
    string? CtaRoute,
    DateTimeOffset? StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    bool IsActive = true);
