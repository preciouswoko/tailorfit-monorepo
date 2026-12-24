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
    ConfirmReceipt confirmReceipt, RequestCompletionExtension requestExtension, AnswerCompletionExtension answerExtension,
    FileItemClaim fileClaim, OrderPhotoUploads photoUploads, AddFabricReturnPhoto addFabricPhoto) : ControllerBase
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
    [Authorize(Policy = AdminPolicies.OrdersWhenAdmin)]
    public async Task<IActionResult> Get(string orderId, CancellationToken ct)
    {
        var result = await getOrder.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{orderId}/timeline")]
    [Authorize(Policy = AdminPolicies.OrdersWhenAdmin)]
    public async Task<IActionResult> Timeline(string orderId, CancellationToken ct)
    {
        var result = await timeline.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{orderId}/transitions")]
    [Authorize(Policy = AdminPolicies.OrdersWhenAdmin)]
    public async Task<IActionResult> Transition(string orderId, [FromBody] OrderTransitionRequest request, CancellationToken ct)
    {
        var result = await transition.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>A pre-signed URL for the tailor's photo: the finished garment (Ready) or fabric going home (FabricReturn).</summary>
    [HttpPost("{orderId}/photos")]
    [Authorize(Roles = "Tailor")]
    public async Task<IActionResult> RequestPhotoUpload(string orderId, [FromBody] OrderPhotoUploadRequest request, CancellationToken ct)
    {
        var result = await photoUploads.RequestAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>The tailor shows the state of the customer's fabric before a rider takes it home after a cancellation.</summary>
    [HttpPost("{orderId}/fabric-return/photo")]
    [Authorize(Roles = "Tailor")]
    public async Task<IActionResult> AddFabricReturnPhoto(string orderId, [FromBody] FabricReturnPhotoRequest request, CancellationToken ct)
    {
        var result = await addFabricPhoto.HandleAsync(User.UserId()!, orderId, request, ct);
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

    /// <summary>The tailor asks once, before the completion date, for a later date (T29). The customer must accept it.</summary>
    [HttpPost("{orderId}/extension")]
    [Authorize(Roles = "Tailor")]
    public async Task<IActionResult> RequestExtension(string orderId, [FromBody] RequestExtensionRequest request, CancellationToken ct)
    {
        var result = await requestExtension.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>The customer accepts or rejects the tailor's request for a later date (T29).</summary>
    [HttpPost("{orderId}/extension/answer")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> AnswerExtension(string orderId, [FromBody] AnswerExtensionRequest request, CancellationToken ct)
    {
        var result = await answerExtension.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Reports the fabric or garment lost or damaged (T29): opens a support ticket and puts the order on hold.</summary>
    [HttpPost("{orderId}/claims")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> FileClaim(string orderId, [FromBody] FileClaimRequest request, CancellationToken ct)
    {
        var result = await fileClaim.HandleAsync(User.UserId()!, User.RoleOrDefault(), orderId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }
}
