using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Application;

namespace TailorFit.Modules.Audit.Api;

/// <summary>The audit log for admins. Read-only by design: entries are never edited or deleted.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Compliance)]
[Route("api/admin/audit")]
public sealed class AdminAuditController(GetAuditEntries list) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? action,
        [FromQuery] string? subjectType,
        [FromQuery] string? subjectId,
        [FromQuery] string? actorUserId,
        [FromQuery] int? page,
        [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var result = await list.HandleAsync(action, subjectType, subjectId, actorUserId, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
