using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>Verified tailors only, filtered by place and price band. Unverified profiles never appear.</summary>
public sealed class BrowseTailors(ITailorProfileRepository profiles, TailorMapper mapper)
{
    public async Task<Result<PagedResponse<TailorSummary>>> HandleAsync(
        string? city, string? countryCode, string? priceBand, PageRequest page, CancellationToken ct = default)
    {
        PriceBand? band = null;
        if (priceBand is not null)
        {
            if (!WireEnum.TryParse<PriceBand>(priceBand, out var parsed))
                return Error.Validation($"priceBand must be one of {WireEnum.Names<PriceBand>()}.");
            band = parsed;
        }

        var search = new TailorSearch(
            VerificationStatus.Verified,
            page,
            string.IsNullOrWhiteSpace(city) ? null : city.Trim(),
            string.IsNullOrWhiteSpace(countryCode) ? null : countryCode.Trim().ToUpperInvariant(),
            band);

        var (items, total) = await profiles.SearchAsync(search, ct);
        return new PagedResponse<TailorSummary>(items.Select(mapper.ToSummary).ToList(), page.Page, page.PageSize, total);
    }
}

public sealed class GetTailor(ITailorProfileRepository profiles, TailorMapper mapper)
{
    public async Task<Result<TailorPublicProfile>> HandleAsync(string tailorId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        return profile is { Status: VerificationStatus.Verified } ? mapper.ToPublic(profile) : Error.NotFound();
    }
}
