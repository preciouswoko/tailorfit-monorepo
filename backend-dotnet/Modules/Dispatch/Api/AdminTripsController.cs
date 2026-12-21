using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;

namespace TailorFit.Modules.Dispatch.Api;

/// <summary>Operations follow every rider trip and can move one to another rider.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Orders)]
[Route("api/admin/dispatch/trips")]
public sealed class AdminTripsController(ListTrips list, GetTrip get, ReassignTrip reassign) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status, [FromQuery] string? orderId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(status, orderId, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{tripId}")]
    public async Task<IActionResult> Get(string tripId, CancellationToken ct)
    {
        var result = await get.HandleAsync(tripId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tripId}/reassign")]
    public async Task<IActionResult> Reassign(string tripId, [FromBody] ReassignTripRequest request, CancellationToken ct)
    {
        var result = await reassign.HandleAsync(User.UserId()!, tripId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
