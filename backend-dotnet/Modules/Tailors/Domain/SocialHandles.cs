namespace TailorFit.Modules.Tailors.Domain;

/// <summary>
/// Optional social media accounts a tailor adds as KYC evidence (an active page with past work helps review).
/// Handles are stored without a leading "@". Seen by the tailor and admins only.
/// </summary>
public sealed record SocialHandles(string? Instagram, string? TikTok, string? Facebook, string? X, string? Website)
{
    public const int MaxHandleLength = 50;
    public const int MaxWebsiteLength = 200;

    public static readonly SocialHandles None = new(null, null, null, null, null);

    /// <summary>Trims values, drops a leading "@" and turns blanks into null.</summary>
    public static SocialHandles Normalize(string? instagram, string? tikTok, string? facebook, string? x, string? website) =>
        new(Handle(instagram), Handle(tikTok), Handle(facebook), Handle(x), string.IsNullOrWhiteSpace(website) ? null : website.Trim());

    /// <summary>Returns the first rule this violates, or null when valid.</summary>
    public string? Validate()
    {
        foreach (var (name, handle) in new[] { ("instagram", Instagram), ("tikTok", TikTok), ("facebook", Facebook), ("x", X) })
        {
            if (handle is not null && !IsValidHandle(handle))
                return $"socialHandles.{name} must be a handle of up to {MaxHandleLength} letters, digits, '.', '_' or '-' (not a link).";
        }

        if (Website is not null && !IsValidWebsite(Website))
            return $"socialHandles.website must be an http or https link of up to {MaxWebsiteLength} characters.";
        return null;
    }

    private static string? Handle(string? value)
    {
        var trimmed = value?.Trim().TrimStart('@');
        return string.IsNullOrEmpty(trimmed) ? null : trimmed;
    }

    private static bool IsValidHandle(string handle) =>
        handle.Length <= MaxHandleLength && handle.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-');

    private static bool IsValidWebsite(string website) =>
        website.Length <= MaxWebsiteLength
        && Uri.TryCreate(website, UriKind.Absolute, out var uri)
        && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);
}
