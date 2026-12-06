using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Application;

namespace TailorFit.Modules.Dispatch.Api;

/// <summary>The signed-in rider's job offers and trips. The rider is always the caller from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Rider")]
[Route("api/riders/me")]
public sealed class RiderTripsController(
    ListMyTripOffers listOffers,
    AcceptTripOffer accept,
    DeclineTripOffer decline,
    ListMyTrips listTrips) : ControllerBase
{
    [HttpGet("offers")]
    public async Task<IActionResult> Offers(CancellationToken ct) =>
        Ok(await listOffers.HandleAsync(User.UserId()!, ct));

    [HttpPost("offers/{offerId}/accept")]
    public async Task<IActionResult> Accept(string offerId, CancellationToken ct)
    {
        var result = await accept.HandleAsync(User.UserId()!, offerId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("offers/{offerId}/decline")]
    public async Task<IActionResult> Decline(string offerId, CancellationToken ct)
    {
        var result = await decline.HandleAsync(User.UserId()!, offerId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("trips")]
    public async Task<IActionResult> Trips([FromQuery] string? group, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listTrips.HandleAsync(User.UserId()!, group, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
