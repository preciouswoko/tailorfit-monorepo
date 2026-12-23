using TailorFit.Modules.Wishlists.Domain;

namespace TailorFit.Modules.Wishlists.Application;

public interface IWishlistRepository
{
    /// <summary>The customer's list with its items, tracked for changes, or null when they never saved anything.</summary>
    Task<Wishlist?> FindForCustomerAsync(string customerUserId, CancellationToken ct = default);

    /// <summary>The list this link opens, or null when the link is wrong or was turned off.</summary>
    Task<Wishlist?> FindByShareTokenAsync(string shareToken, CancellationToken ct = default);

    void Add(Wishlist wishlist);

    /// <summary>Saves, or returns false when another request changed the list first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <param name="BaseUrl">The public wishlist page; the secret is added as the last path segment. Empty turns sharing off.</param>
public sealed record WishlistShareOptions(string? BaseUrl)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(BaseUrl);

    public string LinkFor(string shareToken) => $"{BaseUrl!.TrimEnd('/')}/{shareToken}";
}
