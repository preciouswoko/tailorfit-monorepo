using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Dispatch.Application;

namespace TailorFit.Modules.Dispatch.Api;

/// <summary>
/// Live tracking for an order's customer, its tailor and admins: trips, handover codes, the rider's position and ETA.
/// Caller and role come from the JWT; anyone else gets 404. Live updates follow over SignalR as TripLocation.
/// </summary>
[ApiController]
[Authorize(Roles = "Customer,Tailor,Admin")]
[Authorize(Policy = AdminPolicies.OrdersWhenAdmin)]
[Route("api/orders/{orderId}/tracking")]
public sealed class OrderTrackingController(GetOrderTracking tracking) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string orderId, CancellationToken ct)
    {
        var result = await tracking.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
