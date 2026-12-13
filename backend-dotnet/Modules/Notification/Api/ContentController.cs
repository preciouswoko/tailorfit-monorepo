using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Api;

/// <summary>Public onboarding slides and signed-in user popup designs (T32).</summary>
[ApiController]
[Route("api/content")]
public sealed class ContentController(
    GetPublicOnboardingSlides onboarding,
    GetMyActivePopups activePopups,
    DismissPopup dismissPopup) : ControllerBase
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

    [HttpPost("popups/{popupId}/dismiss")]
    [Authorize(Roles = "Customer,Tailor,Rider")]
    public async Task<IActionResult> Dismiss(string popupId, CancellationToken ct)
    {
        var result = await dismissPopup.HandleAsync(User.UserId()!, popupId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
