using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Tailors.Api;

/// <summary>Any signed-in user browses published designs of verified tailors.</summary>
[ApiController]
[Authorize]
public sealed class DesignsController(
    BrowseDesigns browse, ListBestSellers bestSellers, GetDesign getDesign, ListTailorDesigns tailorDesigns) : ControllerBase
{
    [HttpGet("api/designs")]
    public async Task<IActionResult> Browse(
        [FromQuery] string? search, [FromQuery] string? category, [FromQuery] string? city, [FromQuery] string? countryCode,
        [FromQuery] long? minPrice, [FromQuery] long? maxPrice, [FromQuery] int? maxTurnaroundDays,
        [FromQuery] bool? includeUnavailable, [FromQuery] string? sort, [FromQuery] int? page, [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var result = await browse.HandleAsync(
            search, category, city, countryCode, minPrice, maxPrice, maxTurnaroundDays, includeUnavailable ?? false, sort,
            new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("api/designs/best-sellers")]
    public async Task<IActionResult> BestSellers(
        [FromQuery] string? category, [FromQuery] string? city, [FromQuery] string? countryCode,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await bestSellers.HandleAsync(category, city, countryCode, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("api/designs/{designId}")]
    public async Task<IActionResult> Get(string designId, CancellationToken ct)
    {
        var result = await getDesign.HandleAsync(designId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("api/tailors/{tailorId}/designs")]
    public async Task<IActionResult> ForTailor(string tailorId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await tailorDesigns.HandleAsync(tailorId, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>The tailor's own catalogue. The tailor is always the caller from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Tailor")]
[Route("api/tailors/me/designs")]
public sealed class MyDesignsController(
    ListMyDesigns list,
    GetMyDesign get,
    CreateDesign create,
    UpdateDesign update,
    ArchiveDesign archive,
    PublishDesign publish,
    UnpublishDesign unpublish,
    RequestDesignPhotoUpload addPhoto,
    RemoveDesignPhoto removePhoto,
    RequestDesignVideoUpload setVideo,
    RemoveDesignVideo removeVideo) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(User.UserId()!, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] SaveDesignRequest request, CancellationToken ct)
    {
        var result = await create.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/tailors/me/designs/{result.Value!.DesignId}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpGet("{designId}")]
    public async Task<IActionResult> Get(string designId, CancellationToken ct)
    {
        var result = await get.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("{designId}")]
    public async Task<IActionResult> Update(string designId, [FromBody] SaveDesignRequest request, CancellationToken ct)
    {
        var result = await update.HandleAsync(User.UserId()!, designId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{designId}")]
    public async Task<IActionResult> Archive(string designId, CancellationToken ct)
    {
        var result = await archive.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("{designId}/publish")]
    public async Task<IActionResult> Publish(string designId, CancellationToken ct)
    {
        var result = await publish.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{designId}/unpublish")]
    public async Task<IActionResult> Unpublish(string designId, CancellationToken ct)
    {
        var result = await unpublish.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{designId}/photos")]
    public async Task<IActionResult> AddPhoto(string designId, [FromBody] PhotoUploadRequest request, CancellationToken ct)
    {
        var result = await addPhoto.HandleAsync(User.UserId()!, designId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{designId}/photos/{photoId}")]
    public async Task<IActionResult> RemovePhoto(string designId, string photoId, CancellationToken ct)
    {
        var result = await removePhoto.HandleAsync(User.UserId()!, designId, photoId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("{designId}/video")]
    public async Task<IActionResult> SetVideo(string designId, [FromBody] VideoUploadRequest request, CancellationToken ct)
    {
        var result = await setVideo.HandleAsync(User.UserId()!, designId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("{designId}/video")]
    public async Task<IActionResult> RemoveVideo(string designId, CancellationToken ct)
    {
        var result = await removeVideo.HandleAsync(User.UserId()!, designId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
