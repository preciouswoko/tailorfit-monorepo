using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Api;

/// <summary>Public onboarding slides and signed-in user popup graphics and questionnaires (T32, T35).</summary>
[ApiController]
[Route("api/content")]
public sealed class ContentController(
    GetPublicOnboardingSlides onboarding,
    GetMyActivePopups activePopups,
    GetMyPromoBanners promoBanners,
    DismissPopup dismissPopup,
    SubmitPopupResponse submitPopupResponse) : ControllerBase
{
    /// <summary>Read-only active onboarding slide images shown before sign-in; contains no user data.</summary>
    [HttpGet("onboarding")]
    [AllowAnonymous]
    public async Task<IActionResult> Onboarding(CancellationToken ct) =>
        Ok(await onboarding.HandleAsync(ct));

    [HttpGet("popups/me")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> MyPopups(CancellationToken ct) =>
        Ok(await activePopups.HandleAsync(User.UserId()!, User.RoleOrDefault(), ct));

    [HttpGet("banners/me")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> MyBanners(CancellationToken ct) =>
        Ok(await promoBanners.HandleAsync(User.UserId()!, User.RoleOrDefault(), ct));

    [HttpPost("popups/{popupId}/dismiss")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> Dismiss(string popupId, CancellationToken ct)
    {
        var result = await dismissPopup.HandleAsync(User.UserId()!, popupId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("popups/{popupId}/respond")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> Respond(
        string popupId, [FromBody] SubmitPopupResponseRequest request, CancellationToken ct)
    {
        var result = await submitPopupResponse.HandleAsync(User.UserId()!, User.RoleOrDefault(), popupId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created) : result.Error!.ToActionResult();
    }
}
