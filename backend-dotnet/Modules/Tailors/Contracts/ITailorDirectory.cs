namespace TailorFit.Modules.Tailors.Contracts;

/// <summary>What other modules (catalogue, orders, admin stats) may ask about tailors.</summary>
public interface ITailorDirectory
{
    /// <summary>The tailor profile owned by a user, or null when the user has none.</summary>
    Task<TailorReference?> FindByUserAsync(string userId, CancellationToken ct = default);

    /// <summary>Tailor references for a batch of tailor profile ids.</summary>
    Task<IReadOnlyDictionary<string, TailorReference>> FindByIdsAsync(IReadOnlyCollection<string> tailorIds, CancellationToken ct = default);

    /// <summary>
    /// A fresh, short-lived link to each tailor's cover photo; tailors without one are left out. Never store these links.
    /// </summary>
    Task<IReadOnlyDictionary<string, string>> GetCoverPhotoUrlsAsync(IReadOnlyCollection<string> tailorIds, CancellationToken ct = default);

    /// <summary>
    /// The tailor's business name and workshop address, for the rider collecting from or delivering to them, or null
    /// when the user has no tailor profile.
    /// </summary>
    Task<TailorLocation?> FindLocationAsync(string userId, CancellationToken ct = default);

    /// <summary>How many tailors are waiting for a KYC decision.</summary>
    Task<int> CountPendingVerificationAsync(CancellationToken ct = default);

    /// <summary>True when the tailor with this account is blacklisted by account email, phone or business phone (T41).</summary>
    Task<bool> IsBlacklistedAsync(string userId, CancellationToken ct = default);
}

public record TailorReference(string TailorId, string UserId, bool IsVerified);

public record TailorLocation(
    string BusinessName, string AddressLine, string City, string? Region, string CountryCode, string? PostalCode,
    double Latitude, double Longitude, string? BusinessPhone = null);
