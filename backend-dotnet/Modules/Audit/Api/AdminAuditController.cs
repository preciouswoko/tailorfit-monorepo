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
public sealed class AdminAuditController(
    GetAuditEntries list,
    ListSystemErrorLogs listErrors,
    GetSystemErrorSummary errorSummary,
    ResolveSystemErrorLog resolveError) : ControllerBase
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

    [HttpGet("/api/admin/error-logs")]
    public async Task<IActionResult> ListErrors(
        [FromQuery] string? source,
        [FromQuery] string? search,
        [FromQuery] int? statusCode,
        [FromQuery] bool unresolvedOnly = false,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null,
        CancellationToken ct = default)
    {
        var result = await listErrors.HandleAsync(source, search, statusCode, unresolvedOnly, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("/api/admin/error-logs/summary")]
    public async Task<IActionResult> GetErrorSummary(CancellationToken ct) =>
        Ok(await errorSummary.HandleAsync(ct));

    [HttpPost("/api/admin/error-logs/{errorLogId}/resolve")]
    public async Task<IActionResult> ResolveError(string errorLogId, CancellationToken ct)
    {
        var result = await resolveError.HandleAsync(errorLogId, User.UserId()!, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
