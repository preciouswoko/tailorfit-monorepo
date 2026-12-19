using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>
/// Deleting the caller's own account (T41b). The user id always comes from the JWT. Admin accounts are closed by
/// another admin, not from the app.
/// </summary>
[ApiController]
[Authorize(Roles = "Customer,Tailor,Rider")]
[Route("api/users/me/deletion")]
public sealed class AccountDeletionController(
    GetAccountDeletionStatus getStatus,
    RequestAccountDeletion requestDeletion,
    CancelAccountDeletion cancelDeletion) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await getStatus.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Checks the password, so it shares the sign-in rate limit.</summary>
    [HttpPost]
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> Request([FromBody] RequestAccountDeletionRequest request, CancellationToken ct)
    {
        var result = await requestDeletion.HandleAsync(User.UserId()!, request, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete]
    public async Task<IActionResult> Cancel(CancellationToken ct)
    {
        var result = await cancelDeletion.HandleAsync(User.UserId()!, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
