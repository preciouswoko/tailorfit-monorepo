using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;

namespace TailorFit.Modules.Notification.Application;

public interface IAppContentRepository
{
    Task<IReadOnlyList<OnboardingSlide>> ListOnboardingSlidesAsync(bool activeOnly, CancellationToken ct = default);
    Task<OnboardingSlide?> FindSlideAsync(string slideId, CancellationToken ct = default);
    void AddSlide(OnboardingSlide slide);
    void RemoveSlide(OnboardingSlide slide);

    Task<IReadOnlyList<PopupCampaign>> ListPopupsAsync(bool activeOnly, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, int>> CountDismissalsAsync(IReadOnlyCollection<string> popupIds, CancellationToken ct = default);
    Task<IReadOnlyDictionary<string, int>> CountResponsesAsync(IReadOnlyCollection<string> popupIds, CancellationToken ct = default);
    Task<IReadOnlySet<string>> ListDismissedPopupIdsAsync(string userId, CancellationToken ct = default);
    Task<PopupCampaign?> FindPopupAsync(string popupId, CancellationToken ct = default);
    void AddPopup(PopupCampaign popup);
    void RemovePopup(PopupCampaign popup);
    Task<bool> HasDismissedAsync(string popupId, string userId, CancellationToken ct = default);
    void AddDismissal(PopupDismissal dismissal);
    Task<bool> HasRespondedAsync(string popupId, string userId, CancellationToken ct = default);
    Task<IReadOnlyList<PopupResponse>> ListResponsesAsync(string popupId, CancellationToken ct = default);
    void AddResponse(PopupResponse response);

    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public sealed class AppContentMapper(IObjectStorage storage)
{
    public string? ImageUrl(string? objectKey) =>
        storage.IsConfigured && !string.IsNullOrWhiteSpace(objectKey)
            ? storage.CreatePresignedGetUrl(objectKey, expiresMinutes: 60)
            : null;

    public OnboardingSlideResponse ToSlide(OnboardingSlide slide, bool includeObjectKey) => new(
        slide.Id,
        ImageUrl(slide.ImageObjectKey),
        includeObjectKey ? slide.ImageObjectKey : null,
        slide.Badge,
        slide.Title,
        slide.Description,
        slide.SortOrder,
        slide.IsActive,
        slide.CreatedAtUtc,
        slide.UpdatedAtUtc);

    public PopupCampaignResponse ToPopup(
        PopupCampaign popup, bool includeAdminFields, int dismissalCount = 0, int responseCount = 0)
    {
        var questions = popup.Kind == PopupKind.Questionnaire
            ? popup.ParsedQuestions()
                .Select(q => new PopupQuestionDto(q.Id, q.Prompt, q.Kind.ToString(), q.Options, q.Required))
                .ToList()
            : null;

        return new PopupCampaignResponse(
            popup.Id,
            popup.Name,
            ImageUrl(popup.ImageObjectKey),
            includeAdminFields ? popup.ImageObjectKey : null,
            popup.TargetAudience.ToString(),
            includeAdminFields ? popup.TargetUserIds : [],
            popup.Title,
            popup.Body,
            popup.CtaLabel,
            popup.CtaRoute,
            popup.StartsAtUtc,
            popup.EndsAtUtc,
            popup.IsActive,
            includeAdminFields ? dismissalCount : 0,
            popup.CreatedAtUtc,
            popup.UpdatedAtUtc,
            popup.Kind.ToString(),
            questions,
            includeAdminFields ? responseCount : 0);
    }

    public static (List<PopupQuestion>? Questions, string? Problem) ParseQuestions(IReadOnlyList<PopupQuestionDto>? dtos)
    {
        if (dtos is null) return (null, null);

        var parsed = new List<PopupQuestion>(dtos.Count);
        foreach (var dto in dtos)
        {
            if (string.IsNullOrWhiteSpace(dto.Kind) || !Enum.TryParse<PopupQuestionKind>(dto.Kind.Trim(), true, out var qKind))
                return (null, $"question.kind must be one of {string.Join(", ", Enum.GetNames<PopupQuestionKind>())}.");
            parsed.Add(new PopupQuestion(dto.Id ?? string.Empty, dto.Prompt ?? string.Empty, qKind, dto.Options ?? [], dto.Required));
        }

        return (parsed, null);
    }
}

public sealed class GetPublicOnboardingSlides(IAppContentRepository repo, AppContentMapper mapper)
{
    public async Task<IReadOnlyList<OnboardingSlideResponse>> HandleAsync(CancellationToken ct = default)
    {
        var slides = await repo.ListOnboardingSlidesAsync(activeOnly: true, ct);
        return slides.Select(s => mapper.ToSlide(s, includeObjectKey: false)).ToList();
    }
}

public sealed class GetMyActivePopups(IAppContentRepository repo, AppContentMapper mapper, TimeProvider clock)
{
    public async Task<IReadOnlyList<PopupCampaignResponse>> HandleAsync(string userId, string role, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var active = await repo.ListPopupsAsync(activeOnly: true, ct);
        var dismissed = await repo.ListDismissedPopupIdsAsync(userId, ct);

        return active
            .Where(p => !dismissed.Contains(p.Id) && p.AppliesTo(userId, role, now))
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p => mapper.ToPopup(p, includeAdminFields: false))
            .ToList();
    }
}

/// <summary>Returns all active graphic promo campaigns targeted to the user's role for the home scrolling banner carousel.</summary>
public sealed class GetMyPromoBanners(IAppContentRepository repo, AppContentMapper mapper, TimeProvider clock)
{
    public async Task<IReadOnlyList<PopupCampaignResponse>> HandleAsync(string userId, string role, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var active = await repo.ListPopupsAsync(activeOnly: true, ct);

        return active
            .Where(p => p.Kind == PopupKind.Graphic && p.AppliesTo(userId, role, now))
            .OrderByDescending(p => p.CreatedAtUtc)
            .Select(p => mapper.ToPopup(p, includeAdminFields: false))
            .ToList();
    }
}

public sealed class DismissPopup(IAppContentRepository repo, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string popupId, CancellationToken ct = default)
    {
        var popup = await repo.FindPopupAsync(popupId, ct);
        if (popup is null) return Error.NotFound();

        if (await repo.HasDismissedAsync(popupId, userId, ct))
            return true;

        repo.AddDismissal(PopupDismissal.Create(popupId, userId, clock.GetUtcNow()));
        await repo.TrySaveChangesAsync(ct); // Idempotent even under concurrent double-taps.
        return true;
    }
}

/// <summary>Submits a user's answers to an active questionnaire popup and auto-dismisses it (T35).</summary>
public sealed class SubmitPopupResponse(IAppContentRepository repo, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(
        string userId, string userRole, string popupId, SubmitPopupResponseRequest request, CancellationToken ct = default)
    {
        var popup = await repo.FindPopupAsync(popupId, ct);
        var now = clock.GetUtcNow();
        if (popup is null || !popup.AppliesTo(userId, userRole, now))
            return Error.NotFound();

        if (popup.Kind != PopupKind.Questionnaire)
            return Error.Validation("This popup is not a questionnaire.");

        if (await repo.HasRespondedAsync(popupId, userId, ct))
            return Error.Conflict("You have already responded to this questionnaire.");

        var incoming = (request.Answers ?? [])
            .Select(a => new PopupAnswer(a.QuestionId ?? string.Empty, a.SelectedOptions ?? [], a.RatingValue, a.TextValue))
            .ToList();

        var (cleaned, problem) = popup.ValidateAnswers(incoming);
        if (problem is not null)
            return Error.Validation(problem);

        repo.AddResponse(PopupResponse.Create(popupId, userId, userRole, cleaned, now));
        if (!await repo.HasDismissedAsync(popupId, userId, ct))
            repo.AddDismissal(PopupDismissal.Create(popupId, userId, now));

        if (!await repo.TrySaveChangesAsync(ct))
            return Error.Conflict("You have already responded to this questionnaire.");

        return true;
    }
}

public sealed class ManageOnboardingSlides(
    IAppContentRepository repo,
    IObjectStorage storage,
    IAuditLog audit,
    AppContentMapper mapper,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<OnboardingSlideResponse>> ListAsync(CancellationToken ct = default)
    {
        var slides = await repo.ListOnboardingSlidesAsync(activeOnly: false, ct);
        return slides.Select(s => mapper.ToSlide(s, includeObjectKey: true)).ToList();
    }

    public Result<ContentUploadUrlResponse> CreateUploadUrl(ContentUploadUrlRequest request)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ContentMediaRules.AllowedImageContentTypes.TryGetValue(contentType, out var ext))
            return Error.Validation($"contentType must be one of {string.Join(", ", ContentMediaRules.AllowedImageContentTypes.Keys)}.");
        if (!storage.IsConfigured)
            return Error.Unavailable("Image storage is not configured right now.");

        var key = $"{ContentMediaRules.OnboardingPrefix}{Guid.NewGuid():N}.{ext}";
        var url = storage.CreatePresignedPutUrl(key, contentType);
        return new ContentUploadUrlResponse(key, url);
    }

    public async Task<Result<OnboardingSlideResponse>> CreateAsync(
        string adminUserId, SaveOnboardingSlideRequest request, CancellationToken ct = default)
    {
        var existing = await repo.ListOnboardingSlidesAsync(activeOnly: false, ct);
        if (existing.Count >= OnboardingSlide.MaxSlides)
            return Error.Validation($"You can have at most {OnboardingSlide.MaxSlides} onboarding slides.");

        var now = clock.GetUtcNow();
        var (slide, problem) = OnboardingSlide.Create(
            request.ImageObjectKey, request.Badge, request.Title, request.Description, request.SortOrder, request.IsActive, now);
        if (slide is null) return Error.Validation(problem!);

        repo.AddSlide(slide);
        if (!await repo.TrySaveChangesAsync(ct)) return Error.Conflict("Could not save onboarding slide. Try again.");

        await audit.RecordAsync(adminUserId, AuditActions.OnboardingSlideSaved, AuditSubjectTypes.OnboardingSlide, slide.Id,
            $"Created onboarding slide (order {slide.SortOrder}, active={slide.IsActive})", ct);
        return mapper.ToSlide(slide, includeObjectKey: true);
    }

    public async Task<Result<OnboardingSlideResponse>> UpdateAsync(
        string adminUserId, string slideId, SaveOnboardingSlideRequest request, CancellationToken ct = default)
    {
        var slide = await repo.FindSlideAsync(slideId, ct);
        if (slide is null) return Error.NotFound();

        var oldKey = slide.ImageObjectKey;
        var problem = slide.Update(
            request.ImageObjectKey, request.Badge, request.Title, request.Description, request.SortOrder, request.IsActive, clock.GetUtcNow());
        if (problem is not null) return Error.Validation(problem);

        if (!await repo.TrySaveChangesAsync(ct)) return Error.Conflict("The slide was changed by another request. Reload and try again.");

        if (storage.IsConfigured && !string.Equals(oldKey, slide.ImageObjectKey, StringComparison.Ordinal))
            await storage.DeleteObjectsAsync([oldKey], ct);

        await audit.RecordAsync(adminUserId, AuditActions.OnboardingSlideSaved, AuditSubjectTypes.OnboardingSlide, slide.Id,
            $"Updated onboarding slide (order {slide.SortOrder}, active={slide.IsActive})", ct);
        return mapper.ToSlide(slide, includeObjectKey: true);
    }

    public async Task<Result<bool>> DeleteAsync(string adminUserId, string slideId, CancellationToken ct = default)
    {
        var slide = await repo.FindSlideAsync(slideId, ct);
        if (slide is null) return Error.NotFound();

        var objectKey = slide.ImageObjectKey;
        repo.RemoveSlide(slide);
        if (!await repo.TrySaveChangesAsync(ct)) return Error.Conflict("Could not delete slide. Try again.");

        if (storage.IsConfigured)
            await storage.DeleteObjectsAsync([objectKey], ct);

        await audit.RecordAsync(adminUserId, AuditActions.OnboardingSlideDeleted, AuditSubjectTypes.OnboardingSlide, slideId,
            "Deleted onboarding slide", ct);
        return true;
    }
}

public sealed class ManagePopupCampaigns(
    IAppContentRepository repo,
    IObjectStorage storage,
    IAuditLog audit,
    AppContentMapper mapper,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<PopupCampaignResponse>> ListAsync(CancellationToken ct = default)
    {
        var popups = await repo.ListPopupsAsync(activeOnly: false, ct);
        var ids = popups.Select(p => p.Id).ToList();
        var dismissals = await repo.CountDismissalsAsync(ids, ct);
        var responses = await repo.CountResponsesAsync(ids, ct);
        return popups
            .Select(p => mapper.ToPopup(
                p,
                includeAdminFields: true,
                dismissalCount: dismissals.GetValueOrDefault(p.Id, 0),
                responseCount: responses.GetValueOrDefault(p.Id, 0)))
            .ToList();
    }

    public Result<ContentUploadUrlResponse> CreateUploadUrl(ContentUploadUrlRequest request)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!ContentMediaRules.AllowedImageContentTypes.TryGetValue(contentType, out var ext))
            return Error.Validation($"contentType must be one of {string.Join(", ", ContentMediaRules.AllowedImageContentTypes.Keys)}.");
        if (!storage.IsConfigured)
            return Error.Unavailable("Image storage is not configured right now.");

        var key = $"{ContentMediaRules.PopupPrefix}{Guid.NewGuid():N}.{ext}";
        var url = storage.CreatePresignedPutUrl(key, contentType);
        return new ContentUploadUrlResponse(key, url);
    }

    public async Task<Result<PopupCampaignResponse>> CreateAsync(
        string adminUserId, SavePopupCampaignRequest request, CancellationToken ct = default)
    {
        var (parsedQuestions, qProblem) = AppContentMapper.ParseQuestions(request.Questions);
        if (qProblem is not null) return Error.Validation(qProblem);

        var now = clock.GetUtcNow();
        var (popup, problem) = PopupCampaign.Create(
            request.Name, request.ImageObjectKey, request.TargetAudience, request.TargetUserIds,
            request.Title, request.Body, request.CtaLabel, request.CtaRoute,
            request.StartsAtUtc, request.EndsAtUtc, request.IsActive, now,
            request.Kind, parsedQuestions);
        if (popup is null) return Error.Validation(problem!);

        repo.AddPopup(popup);
        if (!await repo.TrySaveChangesAsync(ct)) return Error.Conflict("Could not save popup campaign. Try again.");

        await audit.RecordAsync(adminUserId, AuditActions.PopupCampaignSaved, AuditSubjectTypes.PopupCampaign, popup.Id,
            $"Created {popup.Kind} popup \"{popup.Name}\" for {popup.TargetAudience} (active={popup.IsActive})", ct);
        return mapper.ToPopup(popup, includeAdminFields: true, dismissalCount: 0, responseCount: 0);
    }

    public async Task<Result<PopupCampaignResponse>> UpdateAsync(
        string adminUserId, string popupId, SavePopupCampaignRequest request, CancellationToken ct = default)
    {
        var popup = await repo.FindPopupAsync(popupId, ct);
        if (popup is null) return Error.NotFound();

        var (parsedQuestions, qProblem) = AppContentMapper.ParseQuestions(request.Questions);
        if (qProblem is not null) return Error.Validation(qProblem);

        var oldKey = popup.ImageObjectKey;
        var problem = popup.Update(
            request.Name, request.ImageObjectKey, request.TargetAudience, request.TargetUserIds,
            request.Title, request.Body, request.CtaLabel, request.CtaRoute,
            request.StartsAtUtc, request.EndsAtUtc, request.IsActive, clock.GetUtcNow(),
            request.Kind, parsedQuestions);
        if (problem is not null) return Error.Validation(problem);

        if (!await repo.TrySaveChangesAsync(ct)) return Error.Conflict("The popup was changed by another request. Reload and try again.");

        if (storage.IsConfigured
            && !string.IsNullOrWhiteSpace(oldKey)
            && !string.Equals(oldKey, popup.ImageObjectKey, StringComparison.Ordinal))
        {
            await storage.DeleteObjectsAsync([oldKey], ct);
        }

        var dismissals = await repo.CountDismissalsAsync([popup.Id], ct);
        var responses = await repo.CountResponsesAsync([popup.Id], ct);
        await audit.RecordAsync(adminUserId, AuditActions.PopupCampaignSaved, AuditSubjectTypes.PopupCampaign, popup.Id,
            $"Updated {popup.Kind} popup \"{popup.Name}\" for {popup.TargetAudience} (active={popup.IsActive})", ct);
        return mapper.ToPopup(
            popup,
            includeAdminFields: true,
            dismissalCount: dismissals.GetValueOrDefault(popup.Id, 0),
            responseCount: responses.GetValueOrDefault(popup.Id, 0));
    }

    public async Task<Result<bool>> DeleteAsync(string adminUserId, string popupId, CancellationToken ct = default)
    {
        var popup = await repo.FindPopupAsync(popupId, ct);
        if (popup is null) return Error.NotFound();

        var objectKey = popup.ImageObjectKey;
        repo.RemovePopup(popup);
        if (!await repo.TrySaveChangesAsync(ct)) return Error.Conflict("Could not delete popup campaign. Try again.");

        if (storage.IsConfigured && !string.IsNullOrWhiteSpace(objectKey))
            await storage.DeleteObjectsAsync([objectKey], ct);

        await audit.RecordAsync(adminUserId, AuditActions.PopupCampaignDeleted, AuditSubjectTypes.PopupCampaign, popupId,
            $"Deleted popup \"{popup.Name}\"", ct);
        return true;
    }

    public async Task<Result<PopupResponsesSummaryResponse>> GetResponsesAsync(string popupId, CancellationToken ct = default)
    {
        var popup = await repo.FindPopupAsync(popupId, ct);
        if (popup is null) return Error.NotFound();

        var responses = await repo.ListResponsesAsync(popupId, ct);
        var questions = popup.ParsedQuestions();
        var parsedEntries = responses
            .Select(r => (Entry: r, Answers: r.ParsedAnswers()))
            .ToList();

        var aggregates = new List<PopupQuestionAggregateDto>(questions.Count);
        foreach (var q in questions)
        {
            var answersForQ = parsedEntries
                .SelectMany(e => e.Answers)
                .Where(a => a.QuestionId == q.Id)
                .ToList();

            var optionCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            if (q.Kind is PopupQuestionKind.SingleChoice or PopupQuestionKind.MultipleChoice)
            {
                foreach (var opt in q.Options)
                    optionCounts[opt] = 0;
                foreach (var ans in answersForQ)
                {
                    foreach (var sel in ans.SelectedOptions)
                        optionCounts[sel] = optionCounts.GetValueOrDefault(sel, 0) + 1;
                }
            }

            double? avgRating = null;
            if (q.Kind == PopupQuestionKind.Rating)
            {
                var ratings = answersForQ.Where(a => a.RatingValue is not null).Select(a => a.RatingValue!.Value).ToList();
                if (ratings.Count > 0)
                    avgRating = Math.Round(ratings.Average(), 2);
            }

            IReadOnlyList<string> sampleText = q.Kind == PopupQuestionKind.Text
                ? answersForQ.Where(a => !string.IsNullOrWhiteSpace(a.TextValue)).Select(a => a.TextValue!).Take(50).ToList()
                : [];

            aggregates.Add(new PopupQuestionAggregateDto(
                q.Id, q.Prompt, q.Kind.ToString(), answersForQ.Count, optionCounts, avgRating, sampleText));
        }

        var entries = parsedEntries
            .Take(100)
            .Select(x => new PopupResponseEntryDto(
                x.Entry.Id,
                x.Entry.UserId,
                x.Entry.UserRole,
                x.Answers.Select(a => new PopupAnswerDto(a.QuestionId, a.SelectedOptions, a.RatingValue, a.TextValue)).ToList(),
                x.Entry.SubmittedAtUtc))
            .ToList();

        return new PopupResponsesSummaryResponse(popup.Id, popup.Name, responses.Count, aggregates, entries);
    }
}
