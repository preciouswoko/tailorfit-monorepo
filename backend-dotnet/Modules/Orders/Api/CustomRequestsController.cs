using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Orders.Api;

/// <summary>Custom design requests (Customer) and competitive quoting board (Verified Tailor).</summary>
[ApiController]
[Authorize]
[Route("api/custom-requests")]
public sealed class CustomRequestsController(
    CreateCustomRequest create,
    ManageCustomRequestPhotos photos,
    PublishCustomRequest publish,
    ListMyCustomRequests listMine,
    GetCustomRequestDetail getDetail,
    CloseCustomRequest close,
    ListTailorCustomRequestBoard board,
    SubmitCustomQuote submitQuote,
    WithdrawCustomQuote withdrawQuote) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Create([FromBody] CreateCustomRequestRequest request, CancellationToken ct)
    {
        var result = await create.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { requestId = result.Value!.RequestId }, result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpGet("me")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Mine([FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listMine.HandleAsync(User.UserId()!, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("board")]
    [Authorize(Roles = "Tailor")]
    public async Task<IActionResult> Board(
        [FromQuery] bool? hasMaterial,
        [FromQuery] string? category,
        [FromQuery] bool quotedOnly = false,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken ct = default)
    {
        var result = await board.HandleAsync(User.UserId()!, hasMaterial, category, quotedOnly, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{requestId}")]
    [Authorize(Roles = "Customer,Tailor")]
    public async Task<IActionResult> Get(string requestId, CancellationToken ct)
    {
        var result = await getDetail.HandleAsync(User.UserId()!, User.RoleOrDefault(), requestId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{requestId}/photos")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> RequestPhotoUpload(
        string requestId, [FromBody] CustomRequestPhotoUploadRequest request, CancellationToken ct)
    {
        var result = await photos.RequestUploadAsync(User.UserId()!, requestId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{requestId}/photos/{photoId}")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> DeletePhoto(string requestId, string photoId, CancellationToken ct)
    {
        var result = await photos.DeleteAsync(User.UserId()!, requestId, photoId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("{requestId}/publish")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Publish(string requestId, CancellationToken ct)
    {
        var result = await publish.HandleAsync(User.UserId()!, requestId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{requestId}/close")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Close(string requestId, CancellationToken ct)
    {
        var result = await close.HandleAsync(User.UserId()!, requestId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("{requestId}/quotes/me")]
    [Authorize(Roles = "Tailor")]
    public async Task<IActionResult> SubmitQuote(
        string requestId, [FromBody] SubmitCustomQuoteRequest request, CancellationToken ct)
    {
        var result = await submitQuote.HandleAsync(User.UserId()!, requestId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{requestId}/quotes/me")]
    [Authorize(Roles = "Tailor")]
    public async Task<IActionResult> WithdrawQuote(string requestId, CancellationToken ct)
    {
        var result = await withdrawQuote.HandleAsync(User.UserId()!, requestId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
