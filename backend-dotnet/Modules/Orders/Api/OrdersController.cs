using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Orders.Api;

/// <summary>Placing orders, each role's lists, and one order's detail, timeline and state changes. Caller and role come from the JWT.</summary>
[ApiController]
[Authorize]
[Route("api/orders")]
public sealed class OrdersController(
    PlaceOrder place, ListMyOrders listMine, GetOrder getOrder, GetOrderTimeline timeline, TransitionOrder transition,
    ConfirmReceipt confirmReceipt) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Place([FromBody] PlaceOrderRequest request, CancellationToken ct)
    {
        var result = await place.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { orderId = result.Value!.OrderId }, result.Value)
            : result.Error!.ToActionResult();
    }

    /// <summary>The checkout breakdown for these choices, without placing the order. Same body as placing; measurements not needed.</summary>
    [HttpPost("quote")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Quote([FromBody] PlaceOrderRequest request, CancellationToken ct)
    {
        var result = await place.QuoteAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("me")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> Mine([FromQuery] string? group, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listMine.HandleAsync(User.UserId()!, User.RoleOrDefault(), group, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{orderId}")]
    public async Task<IActionResult> Get(string orderId, CancellationToken ct)
    {
        var result = await getOrder.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{orderId}/timeline")]
    public async Task<IActionResult> Timeline(string orderId, CancellationToken ct)
    {
        var result = await timeline.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{orderId}/transitions")]
    public async Task<IActionResult> Transition(string orderId, [FromBody] OrderTransitionRequest request, CancellationToken ct)
    {
        var result = await transition.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>The customer has their garment and is happy: the order completes and the tailor is paid.</summary>
    [HttpPost("{orderId}/confirm-receipt")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> ConfirmReceipt(string orderId, CancellationToken ct)
    {
        var result = await confirmReceipt.HandleAsync(User.UserId()!, orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
