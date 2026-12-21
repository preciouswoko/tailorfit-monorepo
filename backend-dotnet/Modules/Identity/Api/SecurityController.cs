using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Application;

namespace TailorFit.Modules.Identity.Api;

/// <summary>The caller's own devices and sign-in history. The user id always comes from the JWT.</summary>
[ApiController]
[Authorize]
[Route("api/security/me")]
public sealed class SecurityController(
    ListMyDevices listDevices,
    RemoveMyDevice removeDevice,
    ListSecurityEvents listEvents,
    SignOutEverywhere signOutEverywhere) : ControllerBase
{
    [HttpGet("devices")]
    public async Task<IActionResult> Devices(CancellationToken ct) =>
        Ok(await listDevices.HandleAsync(User.UserId()!, HttpContext.ClientOrigin(), ct));

    [HttpDelete("devices/{deviceId}")]
    public async Task<IActionResult> RemoveDevice(string deviceId, CancellationToken ct)
    {
        var result = await removeDevice.HandleAsync(User.UserId()!, deviceId, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpGet("events")]
    public async Task<IActionResult> Events([FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listEvents.HandleAsync(User.UserId()!, null, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>"This wasn't me": ends every session, including this one.</summary>
    [HttpPost("sign-out-everywhere")]
    public async Task<IActionResult> SignOutEverywhere(CancellationToken ct)
    {
        await signOutEverywhere.HandleAsync(User.UserId()!, HttpContext.ClientOrigin(), ct);
        return NoContent();
    }
}

/// <summary>Any user's devices and geo-tagged events. Admin only.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Compliance)]
[Route("api/admin/security")]
public sealed class AdminSecurityController(GetUserSecurityOverview overview, ListSecurityEvents listEvents) : ControllerBase
{
    [HttpGet("users/{userId}")]
    public async Task<IActionResult> User(string userId, CancellationToken ct)
    {
        var result = await overview.HandleAsync(userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("events")]
    public async Task<IActionResult> Events(
        [FromQuery] string? type, [FromQuery] string? userId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listEvents.HandleAsync(userId, type, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
