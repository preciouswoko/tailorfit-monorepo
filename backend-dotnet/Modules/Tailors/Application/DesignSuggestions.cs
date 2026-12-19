using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>An orderable design that may be suggested, with its tailor's account and business phone for blacklist screening.</summary>
public sealed record SuggestionCandidate(
    string DesignId,
    string TailorId,
    string TailorUserId,
    string? TailorBusinessPhone,
    string TailorBusinessName,
    string Title,
    string? Description,
    string Category,
    long PriceMinor,
    int TurnaroundDays,
    string? CoverPhotoObjectKey);

public interface IDesignSuggestionPool
{
    /// <summary>Up to <paramref name="size"/> orderable designs (Published, available, tailor Verified) in best-seller order.</summary>
    Task<IReadOnlyList<SuggestionCandidate>> FindAsync(
        string? category, IReadOnlyCollection<string> excludeDesignIds, int size, CancellationToken ct = default);
}

/// <summary>
/// Picks catalogue designs for a design idea (T38). Takes the best sellers, leaves out tailors who are blacklisted
/// (T41: a blacklisted tailor can't be offered to a customer, as in tailor matching), then ranks by keyword hits;
/// the sort is stable, so ties keep best-seller order.
/// </summary>
public sealed class SuggestDesigns(IDesignSuggestionPool pool, TailorBlacklistScreen screen) : IDesignSuggestions
{
    /// <summary>How many top sellers are scored for keywords; enough for a good pick, small enough to rank in memory.</summary>
    public const int PoolSize = 60;

    public async Task<IReadOnlyList<CatalogueSuggestion>> SuggestAsync(DesignSuggestionQuery query, CancellationToken ct = default)
    {
        var limit = Math.Clamp(query.Limit, 1, 50);
        var candidates = await pool.FindAsync(query.Category, query.ExcludeDesignIds ?? [], PoolSize, ct);
        var blocked = await screen.BlockedAsync(
            candidates.Select(c => new TailorToScreen(c.TailorUserId, c.TailorBusinessPhone)).ToList(), ct);

        return candidates
            .Where(c => !blocked.Contains(c.TailorUserId))
            .Select(c => (Design: c, Hits: DesignKeywords.Hits($"{c.Title} {c.Description}", query.Keywords)))
            .OrderByDescending(x => x.Hits)
            .Take(limit)
            .Select(x => new CatalogueSuggestion(
                x.Design.DesignId, x.Design.TailorId, x.Design.TailorBusinessName, x.Design.Title, x.Design.Category,
                x.Design.PriceMinor, Design.Currency, x.Design.TurnaroundDays, x.Design.CoverPhotoObjectKey))
            .ToList();
    }
}
