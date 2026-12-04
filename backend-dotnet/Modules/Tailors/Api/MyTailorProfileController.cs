using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Tailors.Api;

/// <summary>The signed-in tailor's own profile, photos and KYC. The literal "me" wins over <c>api/tailors/{tailorId}</c>.</summary>
[ApiController]
[Authorize(Roles = "Tailor")]
[Route("api/tailors/me")]
public sealed class MyTailorProfileController(
    GetMyTailorProfile getMine,
    SaveMyTailorProfile saveMine,
    RequestTailorPhotoUpload addPhoto,
    RemoveTailorPhoto removePhoto,
    RequestKycDocumentUpload addKycDocument,
    RemoveKycDocument removeKycDocument,
    SubmitForVerification submit) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await getMine.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut]
    public async Task<IActionResult> Save([FromBody] SaveTailorProfileRequest request, CancellationToken ct)
    {
        var result = await saveMine.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("photos")]
    public async Task<IActionResult> AddPhoto([FromBody] PhotoUploadRequest request, CancellationToken ct)
    {
        var result = await addPhoto.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/tailors/me", result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("photos/{photoId}")]
    public async Task<IActionResult> RemovePhoto(string photoId, CancellationToken ct)
    {
        var result = await removePhoto.HandleAsync(User.UserId()!, photoId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("kyc-documents")]
    public async Task<IActionResult> AddKycDocument([FromBody] KycUploadRequest request, CancellationToken ct)
    {
        var result = await addKycDocument.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/tailors/me", result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("kyc-documents/{documentId}")]
    public async Task<IActionResult> RemoveKycDocument(string documentId, CancellationToken ct)
    {
        var result = await removeKycDocument.HandleAsync(User.UserId()!, documentId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("kyc/submit")]
    public async Task<IActionResult> Submit(CancellationToken ct)
    {
        var result = await submit.HandleAsync(User.UserId()!, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
