using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Orders.Api;

/// <summary>Publicly visible published reviews for a design.</summary>
[ApiController]
[Authorize]
[Route("api/designs/{designId}/reviews")]
public sealed class DesignReviewsController(ListDesignReviews list) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(string designId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(designId, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>Customer reviews and delivered-item photos for their own Delivered/Completed orders.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/orders/{orderId}/review")]
public sealed class OrderReviewsController(
    GetMyOrderReview getReview,
    SubmitOrderReview submitReview,
    ManageReviewPhotos photos) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string orderId, CancellationToken ct)
    {
        var result = await getReview.HandleAsync(User.UserId()!, orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut]
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> Submit(string orderId, [FromBody] CreateOrUpdateReviewRequest request, CancellationToken ct)
    {
        var result = await submitReview.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("photos")]
    public async Task<IActionResult> AddPhoto(string orderId, [FromBody] ReviewPhotoUploadRequest request, CancellationToken ct)
    {
        var result = await photos.RequestUploadAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("photos/{photoId}")]
    public async Task<IActionResult> RemovePhoto(string orderId, string photoId, CancellationToken ct)
    {
        var result = await photos.DeletePhotoAsync(User.UserId()!, orderId, photoId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}

/// <summary>Admin review moderation: browse, hide/publish, and delete customer reviews.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Support)]
[Route("api/admin/reviews")]
public sealed class AdminReviewsController(
    ListAdminReviews list,
    ModerateAdminReview moderate,
    DeleteAdminReview delete) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status,
        [FromQuery] string? condition,
        [FromQuery] int? maxRating,
        [FromQuery] string? designId,
        [FromQuery] string? search,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var result = await list.HandleAsync(status, condition, maxRating, designId, search, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{reviewId}/moderate")]
    public async Task<IActionResult> Moderate(string reviewId, [FromBody] ModerateReviewRequest request, CancellationToken ct)
    {
        var result = await moderate.HandleAsync(User.UserId()!, reviewId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{reviewId}")]
    public async Task<IActionResult> Delete(string reviewId, CancellationToken ct)
    {
        var result = await delete.HandleAsync(User.UserId()!, reviewId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
