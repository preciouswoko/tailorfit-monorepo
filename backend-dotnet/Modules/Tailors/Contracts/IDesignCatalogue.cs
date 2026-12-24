namespace TailorFit.Modules.Tailors.Contracts;

/// <summary>What orders may ask of the catalogue. Orders copy these values when placed, so later edits don't change them.</summary>
public interface IDesignCatalogue
{
    /// <summary>The design when a customer can order it now (Published, available, tailor Verified), otherwise null.</summary>
    Task<OrderableDesign?> FindOrderableAsync(string designId, CancellationToken ct = default);

    /// <summary>
    /// What a card shows for each of these designs still Published by a Verified tailor; the rest are left out.
    /// <see cref="DesignCard.IsOrderable"/> is false when the design is unavailable or its tailor is blacklisted.
    /// </summary>
    Task<IReadOnlyList<DesignCard>> ListCardsAsync(IReadOnlyCollection<string> designIds, CancellationToken ct = default);

    /// <summary>
    /// Private storage keys of the design's photos, cover first, whatever its status. Empty when there is no such design.
    /// </summary>
    Task<IReadOnlyList<string>> ListPhotoKeysAsync(string designId, CancellationToken ct = default);

    /// <summary>Counts a completed order towards best sellers.</summary>
    Task RecordCompletedOrderAsync(string designId, CancellationToken ct = default);

    /// <summary>Adds a 1 to 5 star rating to the design's average.</summary>
    Task RecordRatingAsync(string designId, int stars, CancellationToken ct = default);

    /// <summary>Replaces the design's rating aggregate from all currently published reviews.</summary>
    Task SetRatingAggregateAsync(string designId, int ratingCount, int ratingTotal, CancellationToken ct = default);
}

/// <summary>
/// Implemented by modules that keep showing a design photo after the tailor takes it off the design (orders show what
/// the customer picked). The stored file is kept while any of them needs it.
/// </summary>
public interface IDesignPhotoUse
{
    Task<bool> IsInUseAsync(string designId, string objectKey, CancellationToken ct = default);
}

/// <summary>Design suggestions for design ideas (T38): only orderable designs of verified tailors who are not blacklisted.</summary>
public interface IDesignSuggestions
{
    /// <summary>
    /// Orderable designs, best first: in <see cref="DesignSuggestionQuery.Category"/> when given, ranked by how many
    /// keywords their title or description contains, then by best sellers. Designs of blacklisted tailors are left out.
    /// </summary>
    Task<IReadOnlyList<CatalogueSuggestion>> SuggestAsync(DesignSuggestionQuery query, CancellationToken ct = default);
}

/// <summary>Category is a design category name or null for any; designs in ExcludeDesignIds are left out.</summary>
public record DesignSuggestionQuery(
    string? Category, IReadOnlyList<string> Keywords, int Limit, IReadOnlyCollection<string>? ExcludeDesignIds = null);

/// <summary>A suggested design with what an option card shows. The cover photo is a private storage key.</summary>
public record CatalogueSuggestion(
    string DesignId,
    string TailorId,
    string TailorBusinessName,
    string Title,
    string Category,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    string? CoverPhotoObjectKey);

/// <summary>A design as a card shows it. The cover photo is a private storage key.</summary>
public record DesignCard(
    string DesignId, string TailorId, string TailorBusinessName, string Title, long PriceMinor, string Currency, bool IsOrderable,
    string? CoverPhotoObjectKey);

/// <summary>A design a customer can order now, with where its tailor works (delivery is priced from there).</summary>
public record OrderableDesign(
    string DesignId,
    string TailorId,
    string TailorUserId,
    string Title,
    string Category,
    long PriceMinor,
    string Currency,
    int TurnaroundDays,
    double TailorLatitude,
    double TailorLongitude,
    string TailorCity,
    string TailorCountryCode);
