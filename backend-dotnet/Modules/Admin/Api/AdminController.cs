using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.Modules.Admin.Application;

namespace TailorFit.Modules.Admin.Api;

/// <summary>Operational counters for the admin portal. Admin role only.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin")]
public sealed class AdminController(GetAdminStats getAdminStats) : ControllerBase
{
    [HttpGet("stats")]
    public async Task<IActionResult> Stats(CancellationToken ct) =>
        Ok(await getAdminStats.HandleAsync(ct));
}
