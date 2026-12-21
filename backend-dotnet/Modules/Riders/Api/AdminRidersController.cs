using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Riders.Application;
using TailorFit.Modules.Riders.Contracts;

namespace TailorFit.Modules.Riders.Api;

/// <summary>Rider KYC review for admins: the queue, one profile with licence and vehicle links, and the decision.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.UsersKyc)]
[Route("api/admin/riders")]
public sealed class AdminRidersController(
    ListRidersForReview list,
    GetRiderForReview get,
    VerifyRider verify,
    RejectRider reject) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{riderId}")]
    public async Task<IActionResult> Get(string riderId, CancellationToken ct)
    {
        var result = await get.HandleAsync(riderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{riderId}/verify")]
    public async Task<IActionResult> Verify(string riderId, CancellationToken ct)
    {
        var result = await verify.HandleAsync(User.UserId()!, riderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{riderId}/reject")]
    public async Task<IActionResult> Reject(string riderId, [FromBody] RejectRiderRequest request, CancellationToken ct)
    {
        var result = await reject.HandleAsync(User.UserId()!, riderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
