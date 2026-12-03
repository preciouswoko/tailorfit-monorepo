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
