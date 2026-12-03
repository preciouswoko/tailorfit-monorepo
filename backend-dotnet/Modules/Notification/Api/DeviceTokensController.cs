using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Api;

/// <summary>Device tokens belong to the Notification module; the route stays under /api/auth for existing clients.</summary>
[ApiController]
[Route("api/auth/device-token")]
public sealed class DeviceTokensController(RegisterDeviceToken registerDeviceToken) : ControllerBase
{
    [Authorize]
    [HttpPost]
    public async Task<IActionResult> Register([FromBody] RegisterDeviceTokenRequest request, CancellationToken ct)
    {
        var result = await registerDeviceToken.HandleAsync(User.UserId(), request, ct);
        return result.IsSuccess ? Ok(new { saved = true }) : result.Error!.ToActionResult();
    }
}
