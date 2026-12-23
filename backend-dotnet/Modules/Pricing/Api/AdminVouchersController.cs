using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Contracts;

namespace TailorFit.Modules.Pricing.Api;

/// <summary>Discount vouchers, TailorFit's and tailors'. Admin only; adding and stopping one is audit-logged.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin/pricing/vouchers")]
public sealed class AdminVouchersController(ListVouchers list, CreateVoucher create, StopVoucher stop) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? code, [FromQuery] bool? fromTailors, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await list.HandleAsync(code, fromTailors, new PageRequest(page, pageSize), ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateVoucherRequest request, CancellationToken ct)
    {
        var result = await create.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/admin/pricing/vouchers", result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{voucherId}/stop")]
    public async Task<IActionResult> Stop(string voucherId, [FromBody] StopVoucherRequest request, CancellationToken ct)
    {
        var result = await stop.HandleAsync(User.UserId()!, voucherId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
