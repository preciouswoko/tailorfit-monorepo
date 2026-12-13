using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

public interface ITailorProfileRepository
{
    /// <summary>The caller's profile with its photos and KYC documents, tracked for changes.</summary>
    Task<TailorProfile?> FindByUserAsync(string userId, CancellationToken ct = default);

    /// <summary>A profile with its photos and KYC documents, tracked for changes.</summary>
    Task<TailorProfile?> FindAsync(string tailorId, CancellationToken ct = default);

    Task<(IReadOnlyList<TailorProfile> Items, int Total)> SearchAsync(TailorSearch search, CancellationToken ct = default);

    void Add(TailorProfile profile);

    /// <summary>Saves, or returns false when another request changed or created the same profile first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Filters for listing profiles. Browse uses Verified; the admin queue orders oldest submission first.</summary>
public sealed record TailorSearch(
    VerificationStatus Status,
    PageRequest Page,
    string? City = null,
    string? CountryCode = null,
    PriceBand? PriceBand = null,
    bool OldestSubmissionFirst = false);

/// <summary>Lightweight read projection of a verified tailor inside the search bounding box.</summary>
public sealed record TailorMatchCandidate(
    string TailorId,
    string UserId,
    string BusinessName,
    string City,
    string CountryCode,
    double Latitude,
    double Longitude,
    PriceBand PriceBand,
    int LeadTimeDays,
    string? BusinessPhone,
    string? CoverPhotoObjectKey,
    double? AverageRating,
    int RatingCount,
    int CompletedOrders);

public interface ITailorMatchingRepository
{
    /// <summary>Untracked current matching settings, or defaults when none are saved yet.</summary>
    Task<TailorMatchingSettings> ReadSettingsAsync(CancellationToken ct = default);

    /// <summary>Tracked matching settings row; inserts default row if missing.</summary>
    Task<TailorMatchingSettings> GetSettingsAsync(CancellationToken ct = default);

    /// <summary>
    /// Verified tailors inside the latitude/longitude bounding box, pre-filtered by optional category (at least one
    /// Published design in that category) and optional maximum lead time in days.
    /// </summary>
    Task<IReadOnlyList<TailorMatchCandidate>> FindCandidatesInBoxAsync(
        GeoBoundingBox box,
        DesignCategory? category,
        int? maxLeadTimeDays,
        CancellationToken ct = default);

    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}
