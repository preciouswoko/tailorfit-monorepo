using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Application;

namespace TailorFit.Modules.Payments.Api;

/// <summary>Operations: the refund queue and the money totals for the Payouts &amp; Refunds screen. Read-only.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin")]
public sealed class AdminMoneyController(ListRefunds refunds, GetMoneySummary summary) : ControllerBase
{
    [HttpGet("refunds")]
    public async Task<IActionResult> Refunds(
        [FromQuery] string? status, [FromQuery] string? orderId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await refunds.HandleAsync(orderId, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("payments/summary")]
    public async Task<IActionResult> Summary(CancellationToken ct) => Ok(await summary.HandleAsync(ct));
}
