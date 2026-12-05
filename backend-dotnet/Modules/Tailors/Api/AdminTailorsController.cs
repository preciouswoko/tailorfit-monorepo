using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Tailors.Api;

/// <summary>KYC review for admins: the queue, one profile with document links, and the decision.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/tailors")]
public sealed class AdminTailorsController(
    ListTailorsForReview list,
    GetTailorForReview get,
    VerifyTailor verify,
    RejectTailor reject) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{tailorId}")]
    public async Task<IActionResult> Get(string tailorId, CancellationToken ct)
    {
        var result = await get.HandleAsync(tailorId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/verify")]
    public async Task<IActionResult> Verify(string tailorId, CancellationToken ct)
    {
        var result = await verify.HandleAsync(User.UserId()!, tailorId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{tailorId}/reject")]
    public async Task<IActionResult> Reject(string tailorId, [FromBody] RejectTailorRequest request, CancellationToken ct)
    {
        var result = await reject.HandleAsync(User.UserId()!, tailorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
