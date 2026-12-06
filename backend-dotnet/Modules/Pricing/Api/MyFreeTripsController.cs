using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Pricing.Application;

namespace TailorFit.Modules.Pricing.Api;

/// <summary>The signed-in customer's free delivery trips, so the app can show what's left before checkout.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/pricing/me/free-trips")]
public sealed class MyFreeTripsController(GetMyFreeTrips getMine) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await getMine.HandleAsync(User.UserId()!, ct));
}
