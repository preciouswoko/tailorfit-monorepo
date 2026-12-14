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

public record PopupQuestionDto(
    string Id,
    string Prompt,
    string Kind,
    IReadOnlyList<string> Options,
    bool Required = true);

public record PopupAnswerDto(
    string QuestionId,
    IReadOnlyList<string>? SelectedOptions = null,
    int? RatingValue = null,
    string? TextValue = null);

public record SubmitPopupResponseRequest(IReadOnlyList<PopupAnswerDto>? Answers);

public record PopupQuestionAggregateDto(
    string QuestionId,
    string Prompt,
    string Kind,
    int TotalAnswers,
    IReadOnlyDictionary<string, int> OptionCounts,
    double? AverageRating,
    IReadOnlyList<string> SampleTextAnswers);

public record PopupResponseEntryDto(
    string ResponseId,
    string UserId,
    string UserRole,
    IReadOnlyList<PopupAnswerDto> Answers,
    DateTimeOffset SubmittedAtUtc);

public record PopupResponsesSummaryResponse(
    string PopupId,
    string Name,
    int TotalResponses,
    IReadOnlyList<PopupQuestionAggregateDto> Questions,
    IReadOnlyList<PopupResponseEntryDto> Responses);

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
    DateTimeOffset UpdatedAtUtc,
    string Kind = "Graphic",
    IReadOnlyList<PopupQuestionDto>? Questions = null,
    int ResponseCount = 0);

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
    bool IsActive = true,
    string? Kind = null,
    IReadOnlyList<PopupQuestionDto>? Questions = null);
