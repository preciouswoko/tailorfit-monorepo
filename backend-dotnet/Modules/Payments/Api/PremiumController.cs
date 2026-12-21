using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;

namespace TailorFit.Modules.Payments.Api;

/// <summary>A customer's TailorFit Premium (T25). The caller comes from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/subscriptions/me")]
public sealed class MyPremiumController(
    GetMyPremium get, StartPremiumCheckout checkout, CancelMyPremium cancel, GetMyPremiumManageLink manageLink) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await get.HandleAsync(User.UserId()!, ct));

    [HttpPost("checkout")]
    [EnableRateLimiting(RateLimits.Payments)]
    public async Task<IActionResult> Checkout(CancellationToken ct)
    {
        var result = await checkout.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("cancel")]
    public async Task<IActionResult> Cancel(CancellationToken ct)
    {
        var result = await cancel.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("manage-link")]
    public async Task<IActionResult> ManageLink(CancellationToken ct)
    {
        var result = await manageLink.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>Operations: the Premium price and free scans, and one user's subscription with a re-sync.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
public sealed class AdminPremiumController(
    GetPremiumSettings getSettings, SavePremiumSettings saveSettings, GetUserPremium getUser, SyncUserPremium syncUser) : ControllerBase
{
    [HttpGet("api/admin/premium/settings")]
    public async Task<IActionResult> Settings(CancellationToken ct) => Ok(await getSettings.HandleAsync(ct));

    [HttpPut("api/admin/premium/settings")]
    public async Task<IActionResult> SaveSettings([FromBody] SavePremiumSettingsRequest request, CancellationToken ct)
    {
        var result = await saveSettings.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("api/admin/subscriptions/{userId}")]
    public async Task<IActionResult> GetUser(string userId, CancellationToken ct)
    {
        var result = await getUser.HandleAsync(userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("api/admin/subscriptions/{userId}/sync")]
    public async Task<IActionResult> Sync(string userId, CancellationToken ct)
    {
        var result = await syncUser.HandleAsync(User.UserId()!, userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
