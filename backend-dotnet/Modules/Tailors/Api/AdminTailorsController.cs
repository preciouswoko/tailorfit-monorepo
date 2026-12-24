using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Tailors.Api;

/// <summary>KYC review and admin-assisted uploads for tailors.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.UsersKyc)]
[Route("api/admin/tailors")]
public sealed class AdminTailorsController(
    ListTailorsForReview list,
    GetTailorForReview get,
    VerifyTailor verify,
    RejectTailor reject,
    AdminTailorUploads adminUploads) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{tailorId}")]
    public async Task<IActionResult> Get(string tailorId, CancellationToken ct)
    {
        var result = await get.HandleAsync(tailorId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/verify")]
    public async Task<IActionResult> Verify(string tailorId, CancellationToken ct)
    {
        var result = await verify.HandleAsync(User.UserId()!, tailorId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/reject")]
    public async Task<IActionResult> Reject(string tailorId, [FromBody] RejectTailorRequest request, CancellationToken ct)
    {
        var result = await reject.HandleAsync(User.UserId()!, tailorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/photos")]
    public async Task<IActionResult> AddPhoto(string tailorId, [FromBody] PhotoUploadRequest request, CancellationToken ct)
    {
        var result = await adminUploads.RequestPhotoUploadAsync(User.UserId()!, tailorId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{tailorId}/photos/{photoId}")]
    public async Task<IActionResult> DeletePhoto(string tailorId, string photoId, CancellationToken ct)
    {
        var result = await adminUploads.RemovePhotoAsync(User.UserId()!, tailorId, photoId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/kyc-documents")]
    public async Task<IActionResult> AddKycDocument(string tailorId, [FromBody] KycUploadRequest request, CancellationToken ct)
    {
        var result = await adminUploads.RequestKycUploadAsync(User.UserId()!, tailorId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{tailorId}/kyc-documents/{documentId}")]
    public async Task<IActionResult> DeleteKycDocument(string tailorId, string documentId, CancellationToken ct)
    {
        var result = await adminUploads.RemoveKycAsync(User.UserId()!, tailorId, documentId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpGet("{tailorId}/designs")]
    public async Task<IActionResult> ListDesigns(
        string tailorId, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await adminUploads.ListDesignsAsync(tailorId, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/designs")]
    public async Task<IActionResult> CreateDesign(string tailorId, [FromBody] SaveDesignRequest request, CancellationToken ct)
    {
        var result = await adminUploads.CreateDesignAsync(User.UserId()!, tailorId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/designs/{designId}/photos")]
    public async Task<IActionResult> AddDesignPhoto(
        string tailorId, string designId, [FromBody] PhotoUploadRequest request, CancellationToken ct)
    {
        var result = await adminUploads.RequestDesignPhotoUploadAsync(User.UserId()!, tailorId, designId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/designs/{designId}/video")]
    public async Task<IActionResult> SetDesignVideo(
        string tailorId, string designId, [FromBody] VideoUploadRequest request, CancellationToken ct)
    {
        var result = await adminUploads.RequestDesignVideoUploadAsync(User.UserId()!, tailorId, designId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{tailorId}/designs/{designId}/video")]
    public async Task<IActionResult> DeleteDesignVideo(string tailorId, string designId, CancellationToken ct)
    {
        var result = await adminUploads.RemoveDesignVideoAsync(User.UserId()!, tailorId, designId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/designs/{designId}/publish")]
    public async Task<IActionResult> PublishDesign(string tailorId, string designId, CancellationToken ct)
    {
        var result = await adminUploads.PublishDesignAsync(User.UserId()!, tailorId, designId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
