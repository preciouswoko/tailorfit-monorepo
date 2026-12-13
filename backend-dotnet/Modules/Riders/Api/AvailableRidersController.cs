using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Riders.Application;

namespace TailorFit.Modules.Riders.Api;

/// <summary>
/// Verified riders available for customers to pick as a preferred rider at checkout.
/// Returns only safe public summaries; private rider details and live coordinates are never exposed.
/// </summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/riders")]
public sealed class AvailableRidersController(ListAvailableRiders listAvailable) : ControllerBase
{
    [HttpGet("available")]
    public async Task<IActionResult> List([FromQuery] string? city, CancellationToken ct)
    {
        var riders = await listAvailable.HandleAsync(User.UserId()!, city, ct);
        return Ok(riders);
    }
}
