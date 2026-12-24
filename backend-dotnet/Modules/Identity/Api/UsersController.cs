using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>The caller's own account. The user id always comes from the JWT, never from the request.</summary>
[ApiController]
[Authorize]
[Route("api/users/me")]
public sealed class UsersController(
    GetMyProfile getMyProfile,
    UpdateMyProfile updateMyProfile,
    RequestProfilePhotoUpload requestPhotoUpload,
    RemoveProfilePhoto removePhoto,
    ChangePassword changePassword,
    GrantConsent grantConsent,
    WithdrawConsent withdrawConsent) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await getMyProfile.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPatch]
    public async Task<IActionResult> Update([FromBody] UpdateProfileRequest request, CancellationToken ct)
    {
        var result = await updateMyProfile.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("photo")]
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> UploadPhoto([FromBody] ProfilePhotoUploadRequest request, CancellationToken ct)
    {
        var result = await requestPhotoUpload.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("photo")]
    public async Task<IActionResult> DeletePhoto(CancellationToken ct)
    {
        var result = await removePhoto.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("password")]
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request, CancellationToken ct)
    {
        var result = await changePassword.HandleAsync(User.UserId()!, request, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("consents")]
    public async Task<IActionResult> Grant([FromBody] GrantConsentRequest request, CancellationToken ct)
    {
        var result = await grantConsent.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("consents/{purpose}")]
    public async Task<IActionResult> Withdraw(string purpose, CancellationToken ct)
    {
        var result = await withdrawConsent.HandleAsync(User.UserId()!, purpose, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
