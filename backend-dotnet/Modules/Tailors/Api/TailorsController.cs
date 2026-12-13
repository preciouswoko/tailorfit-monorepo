using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Tailors.Api;

/// <summary>Any signed-in user browses verified tailors. The tailor's own profile lives under <c>api/tailors/me</c>.</summary>
[ApiController]
[Authorize]
[Route("api/tailors")]
public sealed class TailorsController(BrowseTailors browse, GetTailor getTailor, ITailorMatchingService matcher) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Browse(
        [FromQuery] string? city, [FromQuery] string? countryCode, [FromQuery] string? priceBand,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await browse.HandleAsync(city, countryCode, priceBand, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("matches")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Matches(
        [FromQuery] double? latitude,
        [FromQuery] double? longitude,
        [FromQuery] string? category,
        [FromQuery] string? priceBand,
        [FromQuery] string? neededBy,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var query = new TailorMatchQuery(latitude, longitude, category, priceBand, neededBy, new PageRequest(page, pageSize));
        var result = await matcher.MatchAsync(query, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{tailorId}")]
    public async Task<IActionResult> Get(string tailorId, CancellationToken ct)
    {
        var result = await getTailor.HandleAsync(tailorId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
