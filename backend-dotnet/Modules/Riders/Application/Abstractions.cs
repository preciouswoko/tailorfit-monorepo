using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Application;

public interface IRiderProfileRepository
{
    /// <summary>The caller's profile with its documents, tracked for changes.</summary>
    Task<RiderProfile?> FindByUserAsync(string userId, CancellationToken ct = default);

    /// <summary>A profile with its documents, tracked for changes.</summary>
    Task<RiderProfile?> FindAsync(string riderId, CancellationToken ct = default);

    Task<(IReadOnlyList<RiderProfile> Items, int Total)> SearchAsync(RiderSearch search, CancellationToken ct = default);

    /// <summary>Online riders last seen before <paramref name="seenBefore"/>, oldest first, tracked for changes.</summary>
    Task<IReadOnlyList<RiderProfile>> FindQuietOnlineAsync(DateTimeOffset seenBefore, int limit, CancellationToken ct = default);

    void Add(RiderProfile profile);

    /// <summary>Saves, or returns false when another request changed or created the same profile first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>The admin queue uses the status filter and orders oldest submission first.</summary>
public sealed record RiderSearch(
    RiderVerificationStatus Status,
    PageRequest Page,
    bool OldestSubmissionFirst = false);

internal static class Messages
{
    public const string NoProfile = "Create your rider profile first (PUT /api/riders/me).";
    public const string ChangedConcurrently = "The profile was changed by another request. Reload and try again.";
    public const string StorageUnavailable = "Photo storage is not configured.";
    public const string LocationUnavailable = "Rider location storage is unavailable.";
    public const string NotVerified = "Your rider profile is not verified. Submit your documents and wait for KYC approval before going online.";
    public const string LicenceExpired = "Your driving licence has expired. Update your profile and resubmit it for review.";
    public const string DueDiligenceIncomplete =
        "Finish your due diligence before going online: add two guarantors and have at least one pass investigation (GET /api/compliance/me).";
    public const string NotOnline = "Go online before sending a location.";
}

/// <summary>Parses the string enums used on the wire. Numeric strings are refused.</summary>
internal static class WireEnum
{
    public static bool TryParse<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        var name = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out result);
    }

    public static string Names<T>() where T : struct, Enum => string.Join(", ", Enum.GetNames<T>());
}
