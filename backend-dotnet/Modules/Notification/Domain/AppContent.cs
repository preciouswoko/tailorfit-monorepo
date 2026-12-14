using System.Text.Json;
using System.Text.Json.Serialization;

namespace TailorFit.Modules.Notification.Domain;

public enum PopupAudience
{
    All,
    Customer,
    Tailor,
    Rider,
    SpecificUsers
}

public enum PopupKind
{
    Graphic,
    Questionnaire
}

public enum PopupQuestionKind
{
    SingleChoice,
    MultipleChoice,
    Rating,
    Text
}

public sealed record PopupQuestion(
    string Id,
    string Prompt,
    PopupQuestionKind Kind,
    IReadOnlyList<string> Options,
    bool Required = true);

public sealed record PopupAnswer(
    string QuestionId,
    IReadOnlyList<string> SelectedOptions,
    int? RatingValue,
    string? TextValue);

internal static class PopupJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };
}

public static class ContentMediaRules
{
    public const string OnboardingPrefix = "content/onboarding/";
    public const string PopupPrefix = "content/popups/";

    public static readonly IReadOnlyDictionary<string, string> AllowedImageContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = "jpg",
            ["image/png"] = "png",
            ["image/webp"] = "webp",
        };

    public static bool IsValidObjectKey(string? objectKey, string expectedPrefix)
    {
        if (string.IsNullOrWhiteSpace(objectKey)) return false;
        var key = objectKey.Trim();
        return key.StartsWith(expectedPrefix, StringComparison.Ordinal)
            && !key.Contains("..", StringComparison.Ordinal)
            && key.Length <= 256;
    }
}

/// <summary>An admin-managed onboarding image slide shown before sign-in (T32).</summary>
public sealed class OnboardingSlide
{
    public const int MaxBadgeLength = 40;
    public const int MaxTitleLength = 100;
    public const int MaxDescriptionLength = 300;
    public const int MaxSlides = 12;

    private OnboardingSlide() { }

    public string Id { get; private set; } = $"OBS-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string ImageObjectKey { get; private set; } = string.Empty;
    public string? Badge { get; private set; }
    public string? Title { get; private set; }
    public string? Description { get; private set; }
    public int SortOrder { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static (OnboardingSlide? Slide, string? Problem) Create(
        string? imageObjectKey, string? badge, string? title, string? description, int sortOrder, bool isActive, DateTimeOffset now)
    {
        var problem = Validate(imageObjectKey, badge, title, description, sortOrder);
        if (problem is not null) return (null, problem);

        return (new OnboardingSlide
        {
            ImageObjectKey = imageObjectKey!.Trim(),
            Badge = Clean(badge),
            Title = Clean(title),
            Description = Clean(description),
            SortOrder = sortOrder,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        }, null);
    }

    public string? Update(
        string? imageObjectKey, string? badge, string? title, string? description, int sortOrder, bool isActive, DateTimeOffset now)
    {
        var problem = Validate(imageObjectKey, badge, title, description, sortOrder);
        if (problem is not null) return problem;

        ImageObjectKey = imageObjectKey!.Trim();
        Badge = Clean(badge);
        Title = Clean(title);
        Description = Clean(description);
        SortOrder = sortOrder;
        IsActive = isActive;
        UpdatedAtUtc = now;
        return null;
    }

    private static string? Validate(string? imageObjectKey, string? badge, string? title, string? description, int sortOrder)
    {
        if (!ContentMediaRules.IsValidObjectKey(imageObjectKey, ContentMediaRules.OnboardingPrefix))
            return "imageObjectKey must come from POST /api/admin/content/onboarding/upload-url.";
        if (Clean(badge)?.Length > MaxBadgeLength)
            return $"badge must be {MaxBadgeLength} characters or fewer.";
        if (Clean(title)?.Length > MaxTitleLength)
            return $"title must be {MaxTitleLength} characters or fewer.";
        if (Clean(description)?.Length > MaxDescriptionLength)
            return $"description must be {MaxDescriptionLength} characters or fewer.";
        if (sortOrder is < 0 or > 1000)
            return "sortOrder must be between 0 and 1000.";
        return null;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>An admin-uploaded in-app popup graphic or questionnaire targeted to All, a user role, or specific user ids (T32, T35).</summary>
public sealed class PopupCampaign
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 100;
    public const int MaxTitleLength = 100;
    public const int MaxBodyLength = 400;
    public const int MaxCtaLabelLength = 40;
    public const int MaxCtaRouteLength = 200;
    public const int MaxSpecificUsers = 200;
    public const int MaxQuestions = 10;
    public const int MaxQuestionPromptLength = 200;
    public const int MaxOptionsPerQuestion = 8;
    public const int MaxOptionLength = 100;
    public const int MaxTextAnswerLength = 500;

    private readonly List<PopupDismissal> _dismissals = [];
    private readonly List<PopupResponse> _responses = [];

    private PopupCampaign() { }

    public string Id { get; private set; } = $"POP-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Name { get; private set; } = string.Empty;
    public PopupKind Kind { get; private set; } = PopupKind.Graphic;
    public string? ImageObjectKey { get; private set; }
    public string? QuestionsJson { get; private set; }
    public PopupAudience TargetAudience { get; private set; }

    /// <summary>Comma-separated target user ids when <see cref="TargetAudience"/> is <see cref="PopupAudience.SpecificUsers"/>.</summary>
    public string? TargetUserIdsCsv { get; private set; }

    public string? Title { get; private set; }
    public string? Body { get; private set; }
    public string? CtaLabel { get; private set; }
    public string? CtaRoute { get; private set; }
    public DateTimeOffset? StartsAtUtc { get; private set; }
    public DateTimeOffset? EndsAtUtc { get; private set; }
    public bool IsActive { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<PopupDismissal> Dismissals => _dismissals;
    public IReadOnlyList<PopupResponse> Responses => _responses;

    public IReadOnlyList<string> TargetUserIds =>
        string.IsNullOrWhiteSpace(TargetUserIdsCsv)
            ? []
            : TargetUserIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public IReadOnlyList<PopupQuestion> ParsedQuestions()
    {
        if (Kind != PopupKind.Questionnaire || string.IsNullOrWhiteSpace(QuestionsJson))
            return [];
        return JsonSerializer.Deserialize<List<PopupQuestion>>(QuestionsJson, PopupJson.Options) ?? [];
    }

    public bool IsLiveAt(DateTimeOffset now) =>
        IsActive
        && (StartsAtUtc is null || now >= StartsAtUtc.Value)
        && (EndsAtUtc is null || now < EndsAtUtc.Value);

    public bool AppliesTo(string userId, string role, DateTimeOffset now)
    {
        if (!IsLiveAt(now)) return false;
        return TargetAudience switch
        {
            PopupAudience.All => true,
            PopupAudience.Customer => string.Equals(role, "Customer", StringComparison.OrdinalIgnoreCase),
            PopupAudience.Tailor => string.Equals(role, "Tailor", StringComparison.OrdinalIgnoreCase),
            PopupAudience.Rider => string.Equals(role, "Rider", StringComparison.OrdinalIgnoreCase),
            PopupAudience.SpecificUsers => TargetUserIds.Contains(userId, StringComparer.Ordinal),
            _ => false
        };
    }

    public static (PopupCampaign? Campaign, string? Problem) Create(
        string? name,
        string? imageObjectKey,
        string? targetAudience,
        IReadOnlyCollection<string>? targetUserIds,
        string? title,
        string? body,
        string? ctaLabel,
        string? ctaRoute,
        DateTimeOffset? startsAtUtc,
        DateTimeOffset? endsAtUtc,
        bool isActive,
        DateTimeOffset now,
        string? kind = null,
        IReadOnlyCollection<PopupQuestion>? questions = null)
    {
        var (parsedKind, audience, cleanedUsers, cleanedQuestions, cleanedImageKey, problem) = Validate(
            name, kind, imageObjectKey, questions, targetAudience, targetUserIds, title, body, ctaLabel, ctaRoute, startsAtUtc, endsAtUtc);
        if (problem is not null) return (null, problem);

        return (new PopupCampaign
        {
            Name = name!.Trim(),
            Kind = parsedKind,
            ImageObjectKey = cleanedImageKey,
            QuestionsJson = parsedKind == PopupKind.Questionnaire
                ? JsonSerializer.Serialize(cleanedQuestions, PopupJson.Options)
                : null,
            TargetAudience = audience,
            TargetUserIdsCsv = cleanedUsers.Count == 0 ? null : string.Join(',', cleanedUsers),
            Title = Clean(title),
            Body = Clean(body),
            CtaLabel = Clean(ctaLabel),
            CtaRoute = Clean(ctaRoute),
            StartsAtUtc = startsAtUtc,
            EndsAtUtc = endsAtUtc,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        }, null);
    }

    public string? Update(
        string? name,
        string? imageObjectKey,
        string? targetAudience,
        IReadOnlyCollection<string>? targetUserIds,
        string? title,
        string? body,
        string? ctaLabel,
        string? ctaRoute,
        DateTimeOffset? startsAtUtc,
        DateTimeOffset? endsAtUtc,
        bool isActive,
        DateTimeOffset now,
        string? kind = null,
        IReadOnlyCollection<PopupQuestion>? questions = null)
    {
        var (parsedKind, audience, cleanedUsers, cleanedQuestions, cleanedImageKey, problem) = Validate(
            name, kind, imageObjectKey, questions, targetAudience, targetUserIds, title, body, ctaLabel, ctaRoute, startsAtUtc, endsAtUtc);
        if (problem is not null) return problem;

        Name = name!.Trim();
        Kind = parsedKind;
        ImageObjectKey = cleanedImageKey;
        QuestionsJson = parsedKind == PopupKind.Questionnaire
            ? JsonSerializer.Serialize(cleanedQuestions, PopupJson.Options)
            : null;
        TargetAudience = audience;
        TargetUserIdsCsv = cleanedUsers.Count == 0 ? null : string.Join(',', cleanedUsers);
        Title = Clean(title);
        Body = Clean(body);
        CtaLabel = Clean(ctaLabel);
        CtaRoute = Clean(ctaRoute);
        StartsAtUtc = startsAtUtc;
        EndsAtUtc = endsAtUtc;
        IsActive = isActive;
        UpdatedAtUtc = now;
        return null;
    }

    public (List<PopupAnswer> Cleaned, string? Problem) ValidateAnswers(IReadOnlyCollection<PopupAnswer>? submitted)
    {
        if (Kind != PopupKind.Questionnaire)
            return ([], "This popup is not a questionnaire.");

        var questions = ParsedQuestions();
        var byId = questions.ToDictionary(q => q.Id, StringComparer.Ordinal);
        var incoming = new Dictionary<string, PopupAnswer>(StringComparer.Ordinal);

        foreach (var raw in submitted ?? [])
        {
            var qid = raw.QuestionId?.Trim() ?? string.Empty;
            if (!byId.ContainsKey(qid))
                return ([], $"Unknown questionId '{qid}'.");
            if (!incoming.TryAdd(qid, raw))
                return ([], $"Duplicate answer for question '{qid}'.");
        }

        var cleaned = new List<PopupAnswer>();
        foreach (var q in questions)
        {
            incoming.TryGetValue(q.Id, out var raw);

            switch (q.Kind)
            {
                case PopupQuestionKind.SingleChoice:
                {
                    var selected = (raw?.SelectedOptions ?? [])
                        .Select(o => o?.Trim() ?? string.Empty)
                        .Where(o => o.Length > 0)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                    if (selected.Count == 0)
                    {
                        if (q.Required) return ([], $"Please answer: \"{q.Prompt}\"");
                        break;
                    }
                    if (selected.Count > 1)
                        return ([], $"Select only one option for \"{q.Prompt}\".");
                    if (!q.Options.Contains(selected[0], StringComparer.Ordinal))
                        return ([], $"Invalid option '{selected[0]}' for \"{q.Prompt}\".");
                    cleaned.Add(new PopupAnswer(q.Id, selected, null, null));
                    break;
                }
                case PopupQuestionKind.MultipleChoice:
                {
                    var selected = (raw?.SelectedOptions ?? [])
                        .Select(o => o?.Trim() ?? string.Empty)
                        .Where(o => o.Length > 0)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                    if (selected.Count == 0)
                    {
                        if (q.Required) return ([], $"Please answer: \"{q.Prompt}\"");
                        break;
                    }
                    foreach (var opt in selected)
                    {
                        if (!q.Options.Contains(opt, StringComparer.Ordinal))
                            return ([], $"Invalid option '{opt}' for \"{q.Prompt}\".");
                    }
                    cleaned.Add(new PopupAnswer(q.Id, selected, null, null));
                    break;
                }
                case PopupQuestionKind.Rating:
                {
                    if (raw?.RatingValue is null)
                    {
                        if (q.Required) return ([], $"Please rate: \"{q.Prompt}\"");
                        break;
                    }
                    if (raw.RatingValue is < 1 or > 5)
                        return ([], $"Rating for \"{q.Prompt}\" must be between 1 and 5.");
                    cleaned.Add(new PopupAnswer(q.Id, [], raw.RatingValue, null));
                    break;
                }
                case PopupQuestionKind.Text:
                {
                    var text = Clean(raw?.TextValue);
                    if (text is null)
                    {
                        if (q.Required) return ([], $"Please answer: \"{q.Prompt}\"");
                        break;
                    }
                    if (text.Length > MaxTextAnswerLength)
                        return ([], $"Answer to \"{q.Prompt}\" must be {MaxTextAnswerLength} characters or fewer.");
                    cleaned.Add(new PopupAnswer(q.Id, [], null, text));
                    break;
                }
            }
        }

        return (cleaned, null);
    }

    private static (
        PopupKind Kind,
        PopupAudience Audience,
        List<string> Users,
        List<PopupQuestion> Questions,
        string? ImageObjectKey,
        string? Problem) Validate(
        string? name,
        string? kind,
        string? imageObjectKey,
        IReadOnlyCollection<PopupQuestion>? questions,
        string? targetAudience,
        IReadOnlyCollection<string>? targetUserIds,
        string? title,
        string? body,
        string? ctaLabel,
        string? ctaRoute,
        DateTimeOffset? startsAtUtc,
        DateTimeOffset? endsAtUtc)
    {
        var cleanName = name?.Trim() ?? string.Empty;
        if (cleanName.Length is < MinNameLength or > MaxNameLength)
            return (default, default, [], [], null, $"name must be between {MinNameLength} and {MaxNameLength} characters.");

        var parsedKind = PopupKind.Graphic;
        if (!string.IsNullOrWhiteSpace(kind) && !Enum.TryParse(kind.Trim(), true, out parsedKind))
            return (default, default, [], [], null, $"kind must be one of {string.Join(", ", Enum.GetNames<PopupKind>())}.");

        string? cleanedImageKey = Clean(imageObjectKey);
        if (parsedKind == PopupKind.Graphic)
        {
            if (!ContentMediaRules.IsValidObjectKey(cleanedImageKey, ContentMediaRules.PopupPrefix))
                return (default, default, [], [], null, "imageObjectKey must come from POST /api/admin/content/popups/upload-url.");
        }
        else if (cleanedImageKey is not null && !ContentMediaRules.IsValidObjectKey(cleanedImageKey, ContentMediaRules.PopupPrefix))
        {
            return (default, default, [], [], null, "imageObjectKey must come from POST /api/admin/content/popups/upload-url.");
        }

        var cleanedQuestions = new List<PopupQuestion>();
        if (parsedKind == PopupKind.Questionnaire)
        {
            var source = questions?.ToList() ?? [];
            if (source.Count is < 1 or > MaxQuestions)
                return (default, default, [], [], null, $"A questionnaire must have between 1 and {MaxQuestions} questions.");

            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < source.Count; i++)
            {
                var q = source[i];
                var id = string.IsNullOrWhiteSpace(q.Id) ? $"q{i + 1}" : q.Id.Trim();
                if (id.Length > 40 || !seenIds.Add(id))
                    return (default, default, [], [], null, $"Question id '{id}' is invalid or duplicated.");

                var prompt = Clean(q.Prompt);
                if (prompt is null || prompt.Length > MaxQuestionPromptLength)
                    return (default, default, [], [], null, $"Each question needs a prompt of 1 to {MaxQuestionPromptLength} characters.");

                List<string> options = [];
                if (q.Kind is PopupQuestionKind.SingleChoice or PopupQuestionKind.MultipleChoice)
                {
                    options = (q.Options ?? [])
                        .Select(o => o?.Trim() ?? string.Empty)
                        .Where(o => o.Length > 0)
                        .Distinct(StringComparer.Ordinal)
                        .ToList();
                    if (options.Count is < 2 or > MaxOptionsPerQuestion)
                        return (default, default, [], [], null, $"Choice question \"{prompt}\" must have between 2 and {MaxOptionsPerQuestion} options.");
                    if (options.Any(o => o.Length > MaxOptionLength))
                        return (default, default, [], [], null, $"Each option in \"{prompt}\" must be {MaxOptionLength} characters or fewer.");
                }

                cleanedQuestions.Add(new PopupQuestion(id, prompt, q.Kind, options, q.Required));
            }
        }

        if (string.IsNullOrWhiteSpace(targetAudience) || !Enum.TryParse<PopupAudience>(targetAudience.Trim(), true, out var audience))
            return (default, default, [], [], null, $"targetAudience must be one of {string.Join(", ", Enum.GetNames<PopupAudience>())}.");

        var users = (targetUserIds ?? [])
            .Select(u => u?.Trim() ?? string.Empty)
            .Where(u => u.Length > 0 && u.Length <= 64 && !u.Contains(','))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (audience == PopupAudience.SpecificUsers)
        {
            if (users.Count == 0)
                return (default, default, [], [], null, "targetUserIds must contain at least one user id when targetAudience is SpecificUsers.");
            if (users.Count > MaxSpecificUsers)
                return (default, default, [], [], null, $"targetUserIds may contain at most {MaxSpecificUsers} user ids.");
        }
        else
        {
            users.Clear();
        }

        if (Clean(title)?.Length > MaxTitleLength)
            return (default, default, [], [], null, $"title must be {MaxTitleLength} characters or fewer.");
        if (Clean(body)?.Length > MaxBodyLength)
            return (default, default, [], [], null, $"body must be {MaxBodyLength} characters or fewer.");
        if (Clean(ctaLabel)?.Length > MaxCtaLabelLength)
            return (default, default, [], [], null, $"ctaLabel must be {MaxCtaLabelLength} characters or fewer.");
        var cleanRoute = Clean(ctaRoute);
        if (cleanRoute is not null)
        {
            if (cleanRoute.Length > MaxCtaRouteLength)
                return (default, default, [], [], null, $"ctaRoute must be {MaxCtaRouteLength} characters or fewer.");
            if (!cleanRoute.StartsWith('/') || cleanRoute.StartsWith("//", StringComparison.Ordinal))
                return (default, default, [], [], null, "ctaRoute must be an in-app path starting with /.");
        }
        if (startsAtUtc is not null && endsAtUtc is not null && endsAtUtc <= startsAtUtc)
            return (default, default, [], [], null, "endsAtUtc must be after startsAtUtc.");

        return (parsedKind, audience, users, cleanedQuestions, cleanedImageKey, null);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class PopupDismissal
{
    private PopupDismissal() { }

    public string PopupCampaignId { get; private set; } = string.Empty;
    public string UserId { get; private set; } = string.Empty;
    public DateTimeOffset DismissedAtUtc { get; private set; }

    public static PopupDismissal Create(string popupCampaignId, string userId, DateTimeOffset now) => new()
    {
        PopupCampaignId = popupCampaignId,
        UserId = userId,
        DismissedAtUtc = now
    };
}

/// <summary>One user's submitted answers to a <see cref="PopupKind.Questionnaire"/> popup (T35).</summary>
public sealed class PopupResponse
{
    private PopupResponse() { }

    public string Id { get; private set; } = $"PRS-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string PopupCampaignId { get; private set; } = string.Empty;
    public string UserId { get; private set; } = string.Empty;
    public string UserRole { get; private set; } = string.Empty;
    public string AnswersJson { get; private set; } = "[]";
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    public IReadOnlyList<PopupAnswer> ParsedAnswers() =>
        string.IsNullOrWhiteSpace(AnswersJson)
            ? []
            : JsonSerializer.Deserialize<List<PopupAnswer>>(AnswersJson, PopupJson.Options) ?? [];

    public static PopupResponse Create(
        string popupCampaignId, string userId, string userRole, IReadOnlyList<PopupAnswer> answers, DateTimeOffset now) => new()
    {
        PopupCampaignId = popupCampaignId,
        UserId = userId,
        UserRole = userRole,
        AnswersJson = JsonSerializer.Serialize(answers, PopupJson.Options),
        SubmittedAtUtc = now
    };
}
