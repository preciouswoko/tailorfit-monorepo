namespace TailorFit.Modules.Orders.Domain;

/// <summary>How the finished garment arrived compared to expectations.</summary>
public enum ReviewCondition
{
    Excellent,
    Good,
    Fair,
    Poor
}

/// <summary>Published reviews show on the design page; Hidden reviews are removed from public view and rating averages.</summary>
public enum ReviewStatus
{
    Published,
    Hidden
}

/// <summary>
/// A verified customer review for a delivered or completed order, including star rating, delivered garment condition,
/// optional comment, up to 4 photos of what they received, and admin moderation state.
/// </summary>
public sealed class DesignReview
{
    public const int MaxCommentLength = 1500;
    public const int MaxModerationNoteLength = 500;
    public const int MaxPhotos = 4;

    public static readonly IReadOnlyDictionary<string, string> AllowedPhotoContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["image/jpeg"] = "jpg",
            ["image/png"] = "png",
            ["image/webp"] = "webp"
        };

    private readonly List<DesignReviewPhoto> _photos = [];

    private DesignReview() { }

    public string Id { get; private set; } = $"REV-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string OrderId { get; private set; } = string.Empty;
    public string? DesignId { get; private set; }
    public string TailorId { get; private set; } = string.Empty;
    public string CustomerUserId { get; private set; } = string.Empty;
    public int Rating { get; private set; }
    public ReviewCondition Condition { get; private set; }
    public string? Comment { get; private set; }
    public ReviewStatus Status { get; private set; } = ReviewStatus.Published;
    public string? AdminModerationNote { get; private set; }
    public string? ModeratedByUserId { get; private set; }
    public DateTimeOffset? ModeratedAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<DesignReviewPhoto> Photos => _photos;
    public bool CanAddPhoto => _photos.Count < MaxPhotos;

    public static (ReviewCondition? Condition, string? Error) Validate(int rating, string? condition, string? comment)
    {
        if (rating is < 1 or > 5)
            return (null, "Rating must be between 1 and 5 stars.");

        var parsedName = Enum.GetNames<ReviewCondition>()
            .FirstOrDefault(n => string.Equals(n, condition?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (parsedName is null)
            return (null, $"Condition must be one of {string.Join(", ", Enum.GetNames<ReviewCondition>())}.");

        if (comment is not null && comment.Trim().Length > MaxCommentLength)
            return (null, $"Review comment must be at most {MaxCommentLength} characters.");

        return (Enum.Parse<ReviewCondition>(parsedName), null);
    }

    public static DesignReview Create(
        string orderId,
        string? designId,
        string tailorId,
        string customerUserId,
        int rating,
        ReviewCondition condition,
        string? comment,
        DateTimeOffset now) => new()
    {
        OrderId = orderId,
        DesignId = designId,
        TailorId = tailorId,
        CustomerUserId = customerUserId,
        Rating = rating,
        Condition = condition,
        Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim(),
        Status = ReviewStatus.Published,
        CreatedAtUtc = now,
        UpdatedAtUtc = now
    };

    public void Update(int rating, ReviewCondition condition, string? comment, DateTimeOffset now)
    {
        Rating = rating;
        Condition = condition;
        Comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        UpdatedAtUtc = now;
    }

    public DesignReviewPhoto AddPhoto(string contentType, DateTimeOffset now)
    {
        var ext = AllowedPhotoContentTypes[contentType];
        var photo = DesignReviewPhoto.Create(Id, contentType, ext, now);
        _photos.Add(photo);
        UpdatedAtUtc = now;
        return photo;
    }

    public DesignReviewPhoto? RemovePhoto(string photoId, DateTimeOffset now)
    {
        var photo = _photos.FirstOrDefault(p => p.Id == photoId);
        if (photo is null) return null;
        _photos.Remove(photo);
        UpdatedAtUtc = now;
        return photo;
    }

    public string? Moderate(ReviewStatus status, string? note, string adminUserId, DateTimeOffset now)
    {
        var trimmed = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (trimmed is not null && trimmed.Length > MaxModerationNoteLength)
            return $"Moderation note must be at most {MaxModerationNoteLength} characters.";

        Status = status;
        AdminModerationNote = trimmed;
        ModeratedByUserId = adminUserId;
        ModeratedAtUtc = now;
        UpdatedAtUtc = now;
        return null;
    }
}

/// <summary>A photo uploaded by the customer showing the garment they received.</summary>
public sealed class DesignReviewPhoto
{
    private DesignReviewPhoto() { }

    public string Id { get; private set; } = $"RPH-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string ReviewId { get; private set; } = string.Empty;
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static DesignReviewPhoto Create(string reviewId, string contentType, string ext, DateTimeOffset now)
    {
        var photo = new DesignReviewPhoto
        {
            ReviewId = reviewId,
            ContentType = contentType,
            CreatedAtUtc = now
        };
        photo.ObjectKey = $"reviews/{reviewId}/{photo.Id}.{ext}";
        return photo;
    }
}
