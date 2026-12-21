using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Api;

/// <summary>Admin CRUD & image upload URLs for onboarding slides and targeted in-app popups (T32).</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Content)]
[Route("api/admin/content")]
public sealed class AdminContentController(
    ManageOnboardingSlides slides,
    ManagePopupCampaigns popups) : ControllerBase
{
    [HttpGet("onboarding")]
    public async Task<IActionResult> ListOnboarding(CancellationToken ct) =>
        Ok(await slides.ListAsync(ct));

    [HttpPost("onboarding/upload-url")]
    public IActionResult CreateOnboardingUploadUrl([FromBody] ContentUploadUrlRequest request)
    {
        var result = slides.CreateUploadUrl(request);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("onboarding")]
    public async Task<IActionResult> CreateOnboarding([FromBody] SaveOnboardingSlideRequest request, CancellationToken ct)
    {
        var result = await slides.CreateAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("onboarding/{slideId}")]
    public async Task<IActionResult> UpdateOnboarding(string slideId, [FromBody] SaveOnboardingSlideRequest request, CancellationToken ct)
    {
        var result = await slides.UpdateAsync(User.UserId()!, slideId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("onboarding/{slideId}")]
    public async Task<IActionResult> DeleteOnboarding(string slideId, CancellationToken ct)
    {
        var result = await slides.DeleteAsync(User.UserId()!, slideId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpGet("popups")]
    public async Task<IActionResult> ListPopups(CancellationToken ct) =>
        Ok(await popups.ListAsync(ct));

    [HttpPost("popups/upload-url")]
    public IActionResult CreatePopupUploadUrl([FromBody] ContentUploadUrlRequest request)
    {
        var result = popups.CreateUploadUrl(request);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("popups")]
    public async Task<IActionResult> CreatePopup([FromBody] SavePopupCampaignRequest request, CancellationToken ct)
    {
        var result = await popups.CreateAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("popups/{popupId}")]
    public async Task<IActionResult> UpdatePopup(string popupId, [FromBody] SavePopupCampaignRequest request, CancellationToken ct)
    {
        var result = await popups.UpdateAsync(User.UserId()!, popupId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("popups/{popupId}")]
    public async Task<IActionResult> DeletePopup(string popupId, CancellationToken ct)
    {
        var result = await popups.DeleteAsync(User.UserId()!, popupId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpGet("popups/{popupId}/responses")]
    public async Task<IActionResult> ListPopupResponses(string popupId, CancellationToken ct)
    {
        var result = await popups.GetResponsesAsync(popupId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
