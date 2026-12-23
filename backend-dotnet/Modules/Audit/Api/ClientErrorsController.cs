using System.Diagnostics;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Audit.Application;
using TailorFit.Modules.Audit.Contracts;

namespace TailorFit.Modules.Audit.Api;

/// <summary>
/// Receives sanitized mobile/web error reports (including sign-in failures) so admins can see who was affected
/// in the Admin Portal Error Logs dashboard.
/// </summary>
[ApiController]
[Route("api/client-errors")]
public sealed class ClientErrorsController(ReportClientError report) : ControllerBase
{
    [AllowAnonymous]
    [HttpPost]
    [RequestSizeLimit(16 * 1024)]
    [EnableRateLimiting(RateLimits.ClientErrors)]
    public async Task<IActionResult> Report([FromBody] ReportClientErrorRequest request, CancellationToken ct)
    {
        var userId = User.UserId();
        var email = User.FindFirstValue(ClaimTypes.Email) ?? User.FindFirstValue("email");
        var role = User.FindFirstValue(ClaimTypes.Role);
        var traceId = Activity.Current?.TraceId.ToString();
        if (string.IsNullOrEmpty(traceId) || traceId == "00000000000000000000000000000000")
            traceId = HttpContext.TraceIdentifier;

        var result = await report.HandleAsync(request, userId, email, role, traceId, ct);
        return result.IsSuccess ? Accepted() : result.Error!.ToActionResult();
    }
}
