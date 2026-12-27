using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Api;

/// <summary>Support reads a user's scans this month and gives extra scans (T25).</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.UsersKyc)]
[Route("api/admin/scan-quota/{userId}")]
public sealed class AdminScanQuotaController(
    GetUserScanQuota get,
    GrantScanQuota grant,
    SetUserMonthlyScanLimit setMonthlyLimit) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(string userId, CancellationToken ct)
    {
        var result = await get.HandleAsync(userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("grants")]
    public async Task<IActionResult> Grant(string userId, [FromBody] GrantScanQuotaRequest request, CancellationToken ct)
    {
        var result = await grant.HandleAsync(User.UserId()!, userId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("monthly-limit")]
    public async Task<IActionResult> SetMonthlyLimit(string userId, [FromBody] SetMonthlyScanLimitRequest request, CancellationToken ct)
    {
        var result = await setMonthlyLimit.HandleAsync(User.UserId()!, userId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
