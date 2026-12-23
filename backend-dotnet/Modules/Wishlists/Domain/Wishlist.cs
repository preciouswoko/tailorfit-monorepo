using System.Security.Cryptography;

namespace TailorFit.Modules.Wishlists.Domain;

/// <summary>
/// The designs a customer wants, one list per customer. Sharing gives it a secret link; whoever has the link sees the
/// list and can pay for items whose order the tailor accepted.
/// </summary>
public sealed class Wishlist
{
    public const int MaxItems = 50;
    public const int MaxDesignIdLength = 16;
    public const int ShareTokenLength = 32;
    private const int ShareTokenBytes = 24;

    private readonly List<WishlistItem> _items = [];

    private Wishlist() { }

    public string Id { get; private set; } = $"WSH-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string CustomerUserId { get; private set; } = string.Empty;

    /// <summary>
    /// The secret in the shared link, or null while the list is private. Kept readable, unlike a sign-in token, because
    /// the app shows the customer the same link again; it opens only the list, never the account.
    /// </summary>
    public string? ShareToken { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public IReadOnlyList<WishlistItem> Items => _items;

    public static Wishlist Create(string customerUserId, DateTimeOffset now) =>
        new() { CustomerUserId = customerUserId, CreatedAtUtc = now };

    /// <summary>Adds the design, or returns why not. Adding one already on the list changes nothing.</summary>
    public string? Add(string designId, DateTimeOffset now)
    {
        if (Contains(designId)) return null;
        if (_items.Count >= MaxItems) return $"A wishlist holds at most {MaxItems} designs. Remove one first.";
        _items.Add(WishlistItem.Create(Id, designId, now));
        return null;
    }

    public void Remove(string designId) => _items.RemoveAll(i => i.DesignId == designId);

    public bool Contains(string designId) => _items.Any(i => i.DesignId == designId);

    /// <summary>Turns the link on. Sharing again keeps the same link, so links already sent still work.</summary>
    public string Share() => ShareToken ??= Convert.ToBase64String(RandomNumberGenerator.GetBytes(ShareTokenBytes)).Replace('+', '-').Replace('/', '_');

    /// <summary>The link stops working for good; sharing later makes a new one.</summary>
    public void StopSharing() => ShareToken = null;
}

public sealed class WishlistItem
{
    private WishlistItem() { }

    public string WishlistId { get; private set; } = string.Empty;
    public string DesignId { get; private set; } = string.Empty;
    public DateTimeOffset AddedAtUtc { get; private set; }

    internal static WishlistItem Create(string wishlistId, string designId, DateTimeOffset now) =>
        new() { WishlistId = wishlistId, DesignId = designId, AddedAtUtc = now };
}
