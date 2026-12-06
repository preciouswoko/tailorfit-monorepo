using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Riders.Api;

/// <summary>
/// The signed-in rider's own profile, KYC documents, online state and location pings. The user id always comes from
/// the JWT.
/// </summary>
[ApiController]
[Authorize(Roles = "Rider")]
[Route("api/riders/me")]
public sealed class MyRiderProfileController(
    GetMyRiderProfile getMine,
    SaveMyRiderProfile saveMine,
    RequestRiderDocumentUpload addDocument,
    RemoveRiderDocument removeDocument,
    SubmitRiderForVerification submit,
    GoOnline goOnline,
    GoOffline goOffline,
    PingRiderLocation pingLocation) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await getMine.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut]
    public async Task<IActionResult> Save([FromBody] SaveRiderProfileRequest request, CancellationToken ct)
    {
        var result = await saveMine.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("documents")]
    public async Task<IActionResult> AddDocument([FromBody] RiderDocumentUploadRequest request, CancellationToken ct)
    {
        var result = await addDocument.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/riders/me", result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("documents/{documentId}")]
    public async Task<IActionResult> RemoveDocument(string documentId, CancellationToken ct)
    {
        var result = await removeDocument.HandleAsync(User.UserId()!, documentId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("kyc/submit")]
    public async Task<IActionResult> Submit(CancellationToken ct)
    {
        var result = await submit.HandleAsync(User.UserId()!, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("online")]
    public async Task<IActionResult> Online(CancellationToken ct)
    {
        var result = await goOnline.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("offline")]
    public async Task<IActionResult> Offline(CancellationToken ct)
    {
        var result = await goOffline.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("location")]
    public async Task<IActionResult> Location([FromBody] RiderLocationPingRequest request, CancellationToken ct)
    {
        var result = await pingLocation.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
