namespace TailorFit.Modules.Tailors.Contracts;

/// <summary>What other modules (catalogue, orders, admin stats) may ask about tailors.</summary>
public interface ITailorDirectory
{
    /// <summary>The tailor profile owned by a user, or null when the user has none.</summary>
    Task<TailorReference?> FindByUserAsync(string userId, CancellationToken ct = default);

    /// <summary>How many tailors are waiting for a KYC decision.</summary>
    Task<int> CountPendingVerificationAsync(CancellationToken ct = default);
}

public record TailorReference(string TailorId, string UserId, bool IsVerified);
