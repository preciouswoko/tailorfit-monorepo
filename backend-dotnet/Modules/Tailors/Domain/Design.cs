namespace TailorFit.Modules.Tailors.Domain;

public enum DesignCategory
{
    Agbada,
    Kaftan,
    Senator,
    Suit,
    Shirt,
    Trousers,
    Dress,
    Gown,
    SkirtAndBlouse,
    Bridal,
    Kids,
    Other
}

/// <summary>Draft: only the tailor sees it. Published: customers see it while the tailor is Verified. Archived: deleted.</summary>
public enum DesignStatus
{
    Draft,
    Published,
    Archived
}

/// <summary>A design's details as the tailor enters them, already checked by <see cref="Design.Validate"/>.</summary>
public sealed record DesignDetails(
    string Title, string? Description, DesignCategory Category, long PriceMinor, int TurnaroundDays, bool IsAvailable);

/// <summary>
/// Something a tailor makes and customers can order. Prices are in kobo. A design is public only when Published and
/// its tailor is Verified; publishing needs at least one photo, and removing the last photo unpublishes it. Archiving
/// hides it for good but keeps the row, so orders that point at it still resolve.
/// </summary>
public sealed class Design
{
    public const string Currency = "NGN";
    public const int MaxTitleLength = 120;
    public const int MaxDescriptionLength = 2000;
    public const long MinPriceMinor = 100_00;
    public const long MaxPriceMinor = 100_000_000_00;
    public const int MaxTurnaroundDays = 120;
    public const int MaxPhotos = 4;
    public const int MaxPerTailor = 200;

    public static readonly IReadOnlyDictionary<string, string> AllowedVideoContentTypes =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["video/mp4"] = "mp4",
            ["video/quicktime"] = "mov",
            ["video/webm"] = "webm"
        };

    private readonly List<DesignPhoto> _photos = [];

    private Design() { }

    public string Id { get; private set; } = Ids.New("DSN");
    public string TailorProfileId { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public DesignCategory Category { get; private set; }
    public long PriceMinor { get; private set; }
    public int TurnaroundDays { get; private set; }
    public bool IsAvailable { get; private set; }
    public DesignStatus Status { get; private set; }
    public int CompletedOrders { get; private set; }
    public int RatingCount { get; private set; }
    public int RatingTotal { get; private set; }

    /// <summary>Stored so best sellers can sort by it; null until the first rating. Orders and reviews update these
    /// counters atomically through <c>IDesignCatalogue</c>.</summary>
    public double? AverageRating { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }
    public DateTimeOffset? PublishedAtUtc { get; private set; }
    public string? VideoObjectKey { get; private set; }
    public string? VideoContentType { get; private set; }

    public IReadOnlyList<DesignPhoto> Photos => _photos;

    public bool CanAddPhoto => _photos.Count < MaxPhotos;
    public bool HasVideo => !string.IsNullOrWhiteSpace(VideoObjectKey);

    public static (DesignDetails? Details, string? Error) Validate(
        string? title, string? description, string? category, long? priceMinor, int? turnaroundDays, bool? isAvailable)
    {
        if (string.IsNullOrWhiteSpace(title) || title.Trim().Length > MaxTitleLength)
            return (null, $"title is required (max {MaxTitleLength} characters).");
        if (description?.Length > MaxDescriptionLength)
            return (null, $"description is too long (max {MaxDescriptionLength} characters).");
        var parsedCategory = Enum.GetNames<DesignCategory>()
            .FirstOrDefault(n => string.Equals(n, category?.Trim(), StringComparison.OrdinalIgnoreCase));
        if (parsedCategory is null)
            return (null, $"category must be one of {string.Join(", ", Enum.GetNames<DesignCategory>())}.");
        if (priceMinor is not (>= MinPriceMinor and <= MaxPriceMinor))
            return (null, $"priceMinor is in kobo and must be between {MinPriceMinor} and {MaxPriceMinor}.");
        if (turnaroundDays is not (>= 1 and <= MaxTurnaroundDays))
            return (null, $"turnaroundDays must be between 1 and {MaxTurnaroundDays}.");
        if (isAvailable is null)
            return (null, "isAvailable is required.");

        return (new DesignDetails(
            title.Trim(),
            string.IsNullOrWhiteSpace(description) ? null : description.Trim(),
            Enum.Parse<DesignCategory>(parsedCategory),
            priceMinor.Value,
            turnaroundDays.Value,
            isAvailable.Value), null);
    }

    public static Design Create(string tailorProfileId, DesignDetails details, DateTimeOffset now)
    {
        var design = new Design { TailorProfileId = tailorProfileId, Status = DesignStatus.Draft, CreatedAtUtc = now };
        design.Update(details, now);
        return design;
    }

    public void Update(DesignDetails details, DateTimeOffset now)
    {
        Title = details.Title;
        Description = details.Description;
        Category = details.Category;
        PriceMinor = details.PriceMinor;
        TurnaroundDays = details.TurnaroundDays;
        IsAvailable = details.IsAvailable;
        UpdatedAtUtc = now;
    }

    /// <summary>Only when <see cref="CanAddPhoto"/>.</summary>
    public DesignPhoto AddPhoto(string contentType, DateTimeOffset now)
    {
        var photo = DesignPhoto.Create(Id, contentType, now);
        _photos.Add(photo);
        UpdatedAtUtc = now;
        return photo;
    }

    /// <summary>Removes the photo; the last photo going sends a Published design back to Draft.</summary>
    public DesignPhoto? RemovePhoto(string photoId, DateTimeOffset now)
    {
        var photo = _photos.FirstOrDefault(p => p.Id == photoId);
        if (photo is null) return null;

        _photos.Remove(photo);
        if (_photos.Count == 0 && Status == DesignStatus.Published) Status = DesignStatus.Draft;
        UpdatedAtUtc = now;
        return photo;
    }

    /// <summary>Sets or replaces the single optional showcase video. Returns the previous object key if replaced.</summary>
    public string? SetVideo(string contentType, DateTimeOffset now)
    {
        var previous = VideoObjectKey;
        VideoObjectKey = $"designs/{Id}/video-{Guid.NewGuid():N}.{AllowedVideoContentTypes[contentType]}";
        VideoContentType = contentType;
        UpdatedAtUtc = now;
        return previous;
    }

    /// <summary>Removes the optional showcase video without changing publish status. Returns the removed object key.</summary>
    public string? RemoveVideo(DateTimeOffset now)
    {
        var previous = VideoObjectKey;
        if (previous is null) return null;

        VideoObjectKey = null;
        VideoContentType = null;
        UpdatedAtUtc = now;
        return previous;
    }

    /// <summary>Only with at least one finished photo (the caller checks storage).</summary>
    public void Publish(DateTimeOffset now)
    {
        Status = DesignStatus.Published;
        PublishedAtUtc ??= now;
        UpdatedAtUtc = now;
    }

    public void Unpublish(DateTimeOffset now)
    {
        Status = DesignStatus.Draft;
        UpdatedAtUtc = now;
    }

    public void Archive(DateTimeOffset now)
    {
        Status = DesignStatus.Archived;
        UpdatedAtUtc = now;
    }
}

/// <summary>A design photo, stored privately and served by pre-signed URL.</summary>
public sealed class DesignPhoto
{
    private DesignPhoto() { }

    public string Id { get; private set; } = Ids.New("DPH");
    public string DesignId { get; private set; } = string.Empty;
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static DesignPhoto Create(string designId, string contentType, DateTimeOffset now)
    {
        var photo = new DesignPhoto { DesignId = designId, ContentType = contentType, CreatedAtUtc = now };
        photo.ObjectKey = $"designs/{designId}/{photo.Id}.{TailorPhoto.AllowedContentTypes[contentType]}";
        return photo;
    }
}

/// <summary>Scores how well a design's text matches keywords from a customer's design idea answers (T38).</summary>
public static class DesignKeywords
{
    /// <summary>How many of the keywords appear in the text, ignoring case.</summary>
    public static int Hits(string? text, IEnumerable<string> keywords)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        return keywords.Count(k => !string.IsNullOrWhiteSpace(k) && text.Contains(k.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
