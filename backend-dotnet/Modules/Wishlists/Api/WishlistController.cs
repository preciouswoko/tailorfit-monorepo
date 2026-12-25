using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Wishlists.Application;
using TailorFit.Modules.Wishlists.Contracts;

namespace TailorFit.Modules.Wishlists.Api;

/// <summary>The customer's own wishlist and its share link. The customer is always the caller from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/wishlist")]
public sealed class WishlistController(
    GetMyWishlist get, AddWishlistItem add, RemoveWishlistItem remove, ReturnWishlistGift returnGift, ShareWishlist share, StopSharingWishlist stopSharing) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await get.HandleAsync(User.UserId()!, ct));

    [HttpPost("items")]
    public async Task<IActionResult> Add([FromBody] AddWishlistItemRequest request, CancellationToken ct)
    {
        var result = await add.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("items/{designId}")]
    public async Task<IActionResult> Remove(string designId, CancellationToken ct)
    {
        var result = await remove.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("items/{designId}/return-gift")]
    public async Task<IActionResult> ReturnGift(string designId, CancellationToken ct)
    {
        var result = await returnGift.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("share")]
    public async Task<IActionResult> Share(CancellationToken ct)
    {
        var result = await share.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("share")]
    public async Task<IActionResult> StopSharing(CancellationToken ct)
    {
        var result = await stopSharing.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}

/// <summary>
/// A shared wishlist, for people without an account. No JWT: the random secret in the link is the proof, the owner can
/// turn it off, and calls are limited per client address.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/shared-wishlists/{shareToken}")]
public sealed class SharedWishlistController(GetSharedWishlist get, PayForSharedItem pay, GetSharedItemPayment payment) : ControllerBase
{
    [HttpGet]
    [EnableRateLimiting(RateLimits.PaymentStatus)]
    public async Task<IActionResult> Get(string shareToken, CancellationToken ct)
    {
        var result = await get.HandleAsync(shareToken, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("items/{designId}/payments")]
    [EnableRateLimiting(RateLimits.Payments)]
    public async Task<IActionResult> Pay(string shareToken, string designId, [FromBody] PayWishlistItemRequest request, CancellationToken ct)
    {
        var result = await pay.HandleAsync(shareToken, designId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("payments/{paymentReference}")]
    [EnableRateLimiting(RateLimits.PaymentStatus)]
    public async Task<IActionResult> Payment(string shareToken, string paymentReference, CancellationToken ct)
    {
        var result = await payment.HandleAsync(shareToken, paymentReference, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
