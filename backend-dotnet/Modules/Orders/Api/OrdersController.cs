using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Orders.Api;

/// <summary>An order's timeline and its state changes. Who the caller is, and their role, come from the JWT.</summary>
[ApiController]
[Authorize]
[Route("api/orders/{orderId}")]
public sealed class OrdersController(GetOrderTimeline timeline, TransitionOrder transition) : ControllerBase
{
    [HttpGet("timeline")]
    public async Task<IActionResult> Timeline(string orderId, CancellationToken ct)
    {
        var result = await timeline.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("transitions")]
    public async Task<IActionResult> Transition(string orderId, [FromBody] OrderTransitionRequest request, CancellationToken ct)
    {
        var result = await transition.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
