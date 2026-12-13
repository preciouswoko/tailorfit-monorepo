using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;

namespace TailorFit.Modules.Dispatch.Api;

/// <summary>The customer chooses a new time for a trip after a missed handover (T29). The customer is the caller from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/orders/{orderId}/trips")]
public sealed class CustomerTripsController(RescheduleTrip reschedule) : ControllerBase
{
    [HttpPost("reschedule")]
    public async Task<IActionResult> Reschedule(string orderId, [FromBody] RescheduleTripRequest request, CancellationToken ct)
    {
        var result = await reschedule.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
