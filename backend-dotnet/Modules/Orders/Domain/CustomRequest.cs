using System.Text.RegularExpressions;

namespace TailorFit.Modules.Orders.Domain;

public enum CustomRequestStatus
{
    Draft,
    Open,
    Awarded,
    Closed,
    Expired
}

public enum CustomQuoteStatus
{
    Submitted,
    Selected,
    Declined,
    Withdrawn
}

/// <summary>
/// A customer's custom design request (T31). The customer uploads 1-4 reference photos, describes what they want,
/// states whether they already have material, and publishes it to verified tailors matched by T30. Matched tailors
/// submit quotes (description, turnaround days, price); the customer picks one to create an immediately Accepted order.
/// </summary>
public sealed partial class CustomRequest
{
    public const int MinTitleLength = 3;
    public const int MaxTitleLength = 120;
    public const int MinDescriptionLength = 10;
    public const int MaxDescriptionLength = 1500;
    public const int MaxCityLength = 80;
    public const int MaxPhotos = 4;
    public const int MaxMatchedTailors = 25;
    public static readonly TimeSpan DefaultExpiry = TimeSpan.FromDays(7);

    /// <summary>The least time the customer gets to pick another quote after their order was cancelled.</summary>
    public static readonly TimeSpan ReopenedExpiry = TimeSpan.FromDays(3);

    public static readonly IReadOnlyList<string> ValidCategories =
    [
        "Agbada", "Kaftan", "Senator", "Suit", "Shirt", "Trousers",
        "Dress", "Gown", "SkirtAndBlouse", "Bridal", "Kids", "Other"
    ];

    public static readonly IReadOnlyDictionary<string, string> AllowedPhotoContentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["image/jpeg"] = "jpg",
        ["image/png"] = "png",
        ["image/webp"] = "webp",
        ["image/heic"] = "heic",
    };

    private readonly List<CustomRequestPhoto> _photos = [];
    private readonly List<CustomRequestMatch> _matches = [];
    private readonly List<CustomRequestQuote> _quotes = [];

    private CustomRequest() { }

    public string Id { get; private set; } = $"CRQ-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomerUserId { get; private set; } = string.Empty;
    public string Title { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string? Category { get; private set; }

    /// <summary>True when the customer supplies their own fabric; false when the tailor supplies material.</summary>
    public bool HasMaterial { get; private set; }

    public DateOnly? NeededBy { get; private set; }
    public double Latitude { get; private set; }
    public double Longitude { get; private set; }
    public string City { get; private set; } = string.Empty;
    public string CountryCode { get; private set; } = string.Empty;
    public CustomRequestStatus Status { get; private set; }
    /// <summary>The design chosen from the customer's fabric photo (T38). Its pictures stand in for uploaded photos.</summary>
    public DesignSpec? DesignSpec { get; private set; }

    public string? SelectedQuoteId { get; private set; }
    public string? OrderId { get; private set; }
    public DateTimeOffset? PublishedAtUtc { get; private set; }
    public DateTimeOffset? ExpiresAtUtc { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public IReadOnlyList<CustomRequestPhoto> Photos => _photos;
    public IReadOnlyList<CustomRequestMatch> Matches => _matches;
    public IReadOnlyList<CustomRequestQuote> Quotes => _quotes;

    /// <summary>Uploaded photos, or the fabric photo and chosen design picture from a design idea.</summary>
    public bool HasPictures => _photos.Count > 0 || DesignSpec is not null;

    public bool CanAddPhoto => Status == CustomRequestStatus.Draft && _photos.Count < MaxPhotos;

    public CustomRequestStatus EffectiveStatus(DateTimeOffset now) =>
        Status == CustomRequestStatus.Open && ExpiresAtUtc is { } exp && now >= exp
            ? CustomRequestStatus.Expired
            : Status;

    public bool IsEffectivelyOpen(DateTimeOffset now) => EffectiveStatus(now) == CustomRequestStatus.Open;

    public static string? NormalizeCategory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return ValidCategories.FirstOrDefault(c => string.Equals(c, value.Trim(), StringComparison.OrdinalIgnoreCase));
    }

    public static (CustomRequest? Request, string? Problem) Create(
        string customerUserId,
        string? title,
        string? description,
        string? category,
        bool hasMaterial,
        DateOnly? neededBy,
        double? latitude,
        double? longitude,
        string? city,
        string? countryCode,
        DateTimeOffset now,
        DesignSpec? designSpec = null)
    {
        var cleanTitle = title?.Trim() ?? string.Empty;
        if (cleanTitle.Length is < MinTitleLength or > MaxTitleLength)
            return (null, $"title must be between {MinTitleLength} and {MaxTitleLength} characters.");

        var cleanDescription = description?.Trim() ?? string.Empty;
        if (cleanDescription.Length is < MinDescriptionLength or > MaxDescriptionLength)
            return (null, $"description must be between {MinDescriptionLength} and {MaxDescriptionLength} characters.");

        string? cleanCategory = null;
        if (string.IsNullOrWhiteSpace(category) && designSpec is not null)
            category = designSpec.Category;
        if (!string.IsNullOrWhiteSpace(category))
        {
            cleanCategory = NormalizeCategory(category);
            if (cleanCategory is null)
                return (null, $"category must be one of {string.Join(", ", ValidCategories)}.");
        }

        if (neededBy is { } date && date < DateOnly.FromDateTime(now.UtcDateTime))
            return (null, "neededBy cannot be in the past.");

        if (latitude is null || longitude is null || latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return (null, "latitude must be between -90 and 90 and longitude between -180 and 180.");

        var cleanCity = city?.Trim() ?? string.Empty;
        if (cleanCity.Length is 0 or > MaxCityLength)
            return (null, $"city is required (max {MaxCityLength} characters).");

        var cleanCountry = countryCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!CountryCodePattern().IsMatch(cleanCountry))
            return (null, "countryCode must be a 2-letter ISO code.");

        return (new CustomRequest
        {
            CustomerUserId = customerUserId,
            Title = cleanTitle,
            Description = cleanDescription,
            Category = cleanCategory,
            HasMaterial = hasMaterial,
            NeededBy = neededBy,
            Latitude = latitude.Value,
            Longitude = longitude.Value,
            City = cleanCity,
            CountryCode = cleanCountry,
            Status = CustomRequestStatus.Draft,
            DesignSpec = designSpec,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        }, null);
    }

    public (CustomRequestPhoto? Photo, string? Problem) AddPhoto(string contentType, DateTimeOffset now)
    {
        if (Status != CustomRequestStatus.Draft)
            return (null, "Photos can only be added while the request is in Draft.");
        if (_photos.Count >= MaxPhotos)
            return (null, $"A custom request holds at most {MaxPhotos} photos.");
        var cleanType = contentType.Trim().ToLowerInvariant();
        if (!AllowedPhotoContentTypes.TryGetValue(cleanType, out var ext))
            return (null, $"contentType must be one of {string.Join(", ", AllowedPhotoContentTypes.Keys)}.");

        var photo = CustomRequestPhoto.Create(Id, cleanType, ext, now);
        _photos.Add(photo);
        UpdatedAtUtc = now;
        return (photo, null);
    }

    /// <summary>
    /// The customer deleted their account (T41b): a request still in Draft or Open is closed, the description goes, the
    /// pin is rounded to about a kilometre and every photo is removed (the caller deletes the files it returns). The
    /// request stays so quotes and any order made from it keep their history.
    /// </summary>
    public IReadOnlyList<CustomRequestPhoto> ErasePersonalDetails(DateTimeOffset now)
    {
        if (EffectiveStatus(now) is CustomRequestStatus.Draft or CustomRequestStatus.Open) Close(now);
        Description = OrderAddress.Removed;
        Latitude = Math.Round(Latitude, 2);
        Longitude = Math.Round(Longitude, 2);
        var removed = _photos.ToList();
        _photos.Clear();
        UpdatedAtUtc = now;
        return removed;
    }

    public CustomRequestPhoto? RemovePhoto(string photoId, DateTimeOffset now)
    {
        if (Status != CustomRequestStatus.Draft) return null;
        var photo = _photos.FirstOrDefault(p => p.Id == photoId);
        if (photo is null) return null;
        _photos.Remove(photo);
        UpdatedAtUtc = now;
        return photo;
    }

    public string? Publish(IReadOnlyList<CustomRequestMatch> matches, DateTimeOffset now)
    {
        if (Status != CustomRequestStatus.Draft)
            return "Only a Draft request can be published.";
        if (!HasPictures)
            return "Upload at least one design photo before publishing.";
        if (matches.Count == 0)
            return "A request needs at least one matched tailor before it can be published.";

        _matches.Clear();
        foreach (var match in matches.Take(MaxMatchedTailors))
            _matches.Add(match);

        Status = CustomRequestStatus.Open;
        PublishedAtUtc = now;
        ExpiresAtUtc = now + DefaultExpiry;
        UpdatedAtUtc = now;
        return null;
    }

    public bool IsMatchedTailor(string tailorId) =>
        _matches.Any(m => string.Equals(m.TailorId, tailorId, StringComparison.Ordinal));

    public CustomRequestMatch? FindMatchForTailor(string tailorId) =>
        _matches.FirstOrDefault(m => string.Equals(m.TailorId, tailorId, StringComparison.Ordinal));

    public string? Close(DateTimeOffset now)
    {
        var effective = EffectiveStatus(now);
        if (effective is not (CustomRequestStatus.Draft or CustomRequestStatus.Open))
            return $"A request in {effective} status cannot be closed.";

        Status = CustomRequestStatus.Closed;
        foreach (var quote in _quotes.Where(q => q.Status == CustomQuoteStatus.Submitted))
            quote.Decline(now);
        UpdatedAtUtc = now;
        return null;
    }

    public (CustomRequestQuote? Quote, bool Created, string? Problem, bool IsConflict) UpsertQuote(
        string tailorId,
        string tailorUserId,
        string? description,
        int? turnaroundDays,
        long? priceMinor,
        DateTimeOffset now)
    {
        if (!IsEffectivelyOpen(now))
            return (null, false, "This custom request is no longer accepting quotes.", true);

        if (!IsMatchedTailor(tailorId))
            return (null, false, "You were not matched to this custom request.", false);

        var validation = CustomRequestQuote.Validate(description, turnaroundDays, priceMinor);
        if (validation is not null)
            return (null, false, validation, false);

        var existing = _quotes.FirstOrDefault(q => string.Equals(q.TailorId, tailorId, StringComparison.Ordinal));
        if (existing is not null)
        {
            if (existing.Status == CustomQuoteStatus.Selected)
                return (null, false, "This quote has already been selected.", true);
            existing.Update(description!.Trim(), turnaroundDays!.Value, priceMinor!.Value, now);
            UpdatedAtUtc = now;
            return (existing, false, null, false);
        }

        var quote = CustomRequestQuote.Create(Id, tailorId, tailorUserId, description!.Trim(), turnaroundDays!.Value, priceMinor!.Value, now);
        _quotes.Add(quote);
        UpdatedAtUtc = now;
        return (quote, true, null, false);
    }

    public (bool Removed, string? Problem, bool IsConflict) WithdrawQuote(string tailorId, DateTimeOffset now)
    {
        var existing = _quotes.FirstOrDefault(q => string.Equals(q.TailorId, tailorId, StringComparison.Ordinal));
        if (existing is null || existing.Status == CustomQuoteStatus.Withdrawn)
            return (false, "No active quote to withdraw.", false);
        if (!IsEffectivelyOpen(now) || existing.Status == CustomQuoteStatus.Selected)
            return (false, "Quotes can only be withdrawn while the request is still open.", true);

        existing.Withdraw(now);
        UpdatedAtUtc = now;
        return (true, null, false);
    }

    public string? AwardQuote(string quoteId, string orderId, DateTimeOffset now)
    {
        if (!IsEffectivelyOpen(now))
            return "This custom request is no longer open.";
        var quote = _quotes.FirstOrDefault(q => string.Equals(q.Id, quoteId, StringComparison.Ordinal));
        if (quote is null || quote.Status != CustomQuoteStatus.Submitted)
            return "That quote is no longer available.";

        quote.Select(now);
        foreach (var other in _quotes.Where(q => q.Id != quote.Id && q.Status == CustomQuoteStatus.Submitted))
            other.Decline(now);

        Status = CustomRequestStatus.Awarded;
        SelectedQuoteId = quote.Id;
        OrderId = orderId;
        UpdatedAtUtc = now;
        return null;
    }

    /// <summary>
    /// The order made from the picked quote was cancelled before it was paid: the request takes quotes again and the
    /// quotes declined when that one was picked are back. The picked quote is back too, unless its tailor cancelled.
    /// </summary>
    public bool ReopenAfterCancelledOrder(string orderId, bool cancelledByTailor, DateTimeOffset now)
    {
        if (Status != CustomRequestStatus.Awarded || !string.Equals(OrderId, orderId, StringComparison.Ordinal)) return false;

        foreach (var quote in _quotes)
        {
            if (quote.Status == CustomQuoteStatus.Selected && cancelledByTailor) quote.Withdraw(now);
            else if (quote.Status is CustomQuoteStatus.Selected or CustomQuoteStatus.Declined) quote.Restore(now);
        }

        Status = CustomRequestStatus.Open;
        SelectedQuoteId = null;
        OrderId = null;
        var earliestExpiry = now + ReopenedExpiry;
        if (ExpiresAtUtc is null || ExpiresAtUtc < earliestExpiry) ExpiresAtUtc = earliestExpiry;
        UpdatedAtUtc = now;
        return true;
    }

    [GeneratedRegex("^[A-Z]{2}$")]
    private static partial Regex CountryCodePattern();
}

public sealed class CustomRequestPhoto
{
    private CustomRequestPhoto() { }

    public string Id { get; private set; } = $"CRP-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomRequestId { get; private set; } = string.Empty;
    public string ObjectKey { get; private set; } = string.Empty;
    public string ContentType { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }

    internal static CustomRequestPhoto Create(string requestId, string contentType, string ext, DateTimeOffset now)
    {
        var photo = new CustomRequestPhoto
        {
            CustomRequestId = requestId,
            ContentType = contentType,
            CreatedAtUtc = now
        };
        photo.ObjectKey = $"custom-requests/{requestId}/{photo.Id}.{ext}";
        return photo;
    }
}

public sealed class CustomRequestMatch
{
    private CustomRequestMatch() { }

    public string CustomRequestId { get; private set; } = string.Empty;
    public string TailorId { get; private set; } = string.Empty;
    public string TailorUserId { get; private set; } = string.Empty;
    public string BusinessName { get; private set; } = string.Empty;
    public string City { get; private set; } = string.Empty;
    public double? AverageRating { get; private set; }
    public int RatingCount { get; private set; }
    public int CompletedOrders { get; private set; }
    public double DistanceKm { get; private set; }
    public double Score { get; private set; }

    public static CustomRequestMatch Create(
        string requestId,
        string tailorId,
        string tailorUserId,
        string businessName,
        string city,
        double? averageRating,
        int ratingCount,
        int completedOrders,
        double distanceKm,
        double score) => new()
        {
            CustomRequestId = requestId,
            TailorId = tailorId,
            TailorUserId = tailorUserId,
            BusinessName = businessName,
            City = city,
            AverageRating = averageRating,
            RatingCount = ratingCount,
            CompletedOrders = completedOrders,
            DistanceKm = distanceKm,
            Score = score
        };
}

public sealed class CustomRequestQuote
{
    public const int MinDescriptionLength = 5;
    public const int MaxDescriptionLength = 1000;
    public const int MinTurnaroundDays = 1;
    public const int MaxTurnaroundDays = 365;
    public const long MinPriceMinor = 10_000;
    public const long MaxPriceMinor = 100_000_000_00; // NGN 100,000,000
    public const string DefaultCurrency = "NGN";

    private CustomRequestQuote() { }

    public string Id { get; private set; } = $"CRQ-{Guid.NewGuid():N}"[..16].ToUpperInvariant().Replace("CRQ-", "CQT-");
    public string CustomRequestId { get; private set; } = string.Empty;
    public string TailorId { get; private set; } = string.Empty;
    public string TailorUserId { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public int TurnaroundDays { get; private set; }
    public long PriceMinor { get; private set; }
    public string Currency { get; private set; } = DefaultCurrency;
    public CustomQuoteStatus Status { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static string? Validate(string? description, int? turnaroundDays, long? priceMinor)
    {
        var clean = description?.Trim() ?? string.Empty;
        if (clean.Length is < MinDescriptionLength or > MaxDescriptionLength)
            return $"description must be between {MinDescriptionLength} and {MaxDescriptionLength} characters.";
        if (turnaroundDays is null || turnaroundDays < MinTurnaroundDays || turnaroundDays > MaxTurnaroundDays)
            return $"turnaroundDays must be between {MinTurnaroundDays} and {MaxTurnaroundDays}.";
        if (priceMinor is null || priceMinor < MinPriceMinor || priceMinor > MaxPriceMinor)
            return $"priceMinor must be between {MinPriceMinor} and {MaxPriceMinor} kobo.";
        return null;
    }

    internal static CustomRequestQuote Create(
        string requestId, string tailorId, string tailorUserId, string description, int turnaroundDays, long priceMinor, DateTimeOffset now) => new()
        {
            CustomRequestId = requestId,
            TailorId = tailorId,
            TailorUserId = tailorUserId,
            Description = description,
            TurnaroundDays = turnaroundDays,
            PriceMinor = priceMinor,
            Currency = DefaultCurrency,
            Status = CustomQuoteStatus.Submitted,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };

    internal void Update(string description, int turnaroundDays, long priceMinor, DateTimeOffset now)
    {
        Description = description;
        TurnaroundDays = turnaroundDays;
        PriceMinor = priceMinor;
        Status = CustomQuoteStatus.Submitted;
        UpdatedAtUtc = now;
    }

    internal void Select(DateTimeOffset now)
    {
        Status = CustomQuoteStatus.Selected;
        UpdatedAtUtc = now;
    }

    internal void Decline(DateTimeOffset now)
    {
        Status = CustomQuoteStatus.Declined;
        UpdatedAtUtc = now;
    }

    internal void Restore(DateTimeOffset now)
    {
        Status = CustomQuoteStatus.Submitted;
        UpdatedAtUtc = now;
    }

    internal void Withdraw(DateTimeOffset now)
    {
        Status = CustomQuoteStatus.Withdrawn;
        UpdatedAtUtc = now;
    }
}
