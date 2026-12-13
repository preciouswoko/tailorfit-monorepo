namespace TailorFit.Modules.Notification.Domain;

public enum PopupAudience
{
    All,
    Customer,
    Tailor,
    Rider,
    SpecificUsers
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

/// <summary>An admin-uploaded in-app popup graphic targeted to All, a user role, or specific user ids (T32).</summary>
public sealed class PopupCampaign
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 100;
    public const int MaxTitleLength = 100;
    public const int MaxBodyLength = 400;
    public const int MaxCtaLabelLength = 40;
    public const int MaxCtaRouteLength = 200;
    public const int MaxSpecificUsers = 200;

    private readonly List<PopupDismissal> _dismissals = [];

    private PopupCampaign() { }

    public string Id { get; private set; } = $"POP-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Name { get; private set; } = string.Empty;
    public string ImageObjectKey { get; private set; } = string.Empty;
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

    public IReadOnlyList<string> TargetUserIds =>
        string.IsNullOrWhiteSpace(TargetUserIdsCsv)
            ? []
            : TargetUserIdsCsv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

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
        DateTimeOffset now)
    {
        var (audience, cleanedUsers, problem) = Validate(
            name, imageObjectKey, targetAudience, targetUserIds, title, body, ctaLabel, ctaRoute, startsAtUtc, endsAtUtc);
        if (problem is not null) return (null, problem);

        return (new PopupCampaign
        {
            Name = name!.Trim(),
            ImageObjectKey = imageObjectKey!.Trim(),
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
        DateTimeOffset now)
    {
        var (audience, cleanedUsers, problem) = Validate(
            name, imageObjectKey, targetAudience, targetUserIds, title, body, ctaLabel, ctaRoute, startsAtUtc, endsAtUtc);
        if (problem is not null) return problem;

        Name = name!.Trim();
        ImageObjectKey = imageObjectKey!.Trim();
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

    private static (PopupAudience Audience, List<string> Users, string? Problem) Validate(
        string? name,
        string? imageObjectKey,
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
            return (default, [], $"name must be between {MinNameLength} and {MaxNameLength} characters.");
        if (!ContentMediaRules.IsValidObjectKey(imageObjectKey, ContentMediaRules.PopupPrefix))
            return (default, [], "imageObjectKey must come from POST /api/admin/content/popups/upload-url.");
        if (string.IsNullOrWhiteSpace(targetAudience) || !Enum.TryParse<PopupAudience>(targetAudience.Trim(), true, out var audience))
            return (default, [], $"targetAudience must be one of {string.Join(", ", Enum.GetNames<PopupAudience>())}.");

        var users = (targetUserIds ?? [])
            .Select(u => u?.Trim() ?? string.Empty)
            .Where(u => u.Length > 0 && u.Length <= 64 && !u.Contains(','))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (audience == PopupAudience.SpecificUsers)
        {
            if (users.Count == 0)
                return (default, [], "targetUserIds must contain at least one user id when targetAudience is SpecificUsers.");
            if (users.Count > MaxSpecificUsers)
                return (default, [], $"targetUserIds may contain at most {MaxSpecificUsers} user ids.");
        }
        else
        {
            users.Clear();
        }

        if (Clean(title)?.Length > MaxTitleLength)
            return (default, [], $"title must be {MaxTitleLength} characters or fewer.");
        if (Clean(body)?.Length > MaxBodyLength)
            return (default, [], $"body must be {MaxBodyLength} characters or fewer.");
        if (Clean(ctaLabel)?.Length > MaxCtaLabelLength)
            return (default, [], $"ctaLabel must be {MaxCtaLabelLength} characters or fewer.");
        var cleanRoute = Clean(ctaRoute);
        if (cleanRoute is not null)
        {
            if (cleanRoute.Length > MaxCtaRouteLength)
                return (default, [], $"ctaRoute must be {MaxCtaRouteLength} characters or fewer.");
            if (!cleanRoute.StartsWith('/') || cleanRoute.StartsWith("//", StringComparison.Ordinal))
                return (default, [], "ctaRoute must be an in-app path starting with /.");
        }
        if (startsAtUtc is not null && endsAtUtc is not null && endsAtUtc <= startsAtUtc)
            return (default, [], "endsAtUtc must be after startsAtUtc.");

        return (audience, users, null);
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
