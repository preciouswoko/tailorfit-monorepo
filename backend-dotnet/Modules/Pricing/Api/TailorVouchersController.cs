using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Contracts;

namespace TailorFit.Modules.Pricing.Api;

/// <summary>The signed-in tailor's own discount codes, for orders with them.</summary>
[ApiController]
[Authorize(Roles = "Tailor")]
[Route("api/pricing/me/tailor-vouchers")]
public sealed class TailorVouchersController(ListTailorVouchers list, CreateTailorVoucher create, StopTailorVoucher stop) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await list.HandleAsync(User.UserId()!, new PageRequest(page, pageSize), ct));

    /// <summary>Rate-limited because "already taken" would otherwise let someone test for other people's codes.</summary>
    [HttpPost]
    [EnableRateLimiting(RateLimits.Vouchers)]
    public async Task<IActionResult> Create([FromBody] CreateTailorVoucherRequest request, CancellationToken ct)
    {
        var result = await create.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/pricing/me/tailor-vouchers", result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{voucherId}/stop")]
    public async Task<IActionResult> Stop(string voucherId, CancellationToken ct)
    {
        var result = await stop.HandleAsync(User.UserId()!, voucherId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
