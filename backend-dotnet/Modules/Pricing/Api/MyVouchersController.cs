using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Contracts;

namespace TailorFit.Modules.Pricing.Api;

/// <summary>The signed-in customer's vouchers. One is used by sending its code with a quote and an order.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/pricing/me/vouchers")]
public sealed class MyVouchersController(ListMyVouchers listMine, SaveMyVoucher save) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? tailorId, CancellationToken ct) =>
        Ok(await listMine.HandleAsync(User.UserId()!, tailorId, ct));

    [HttpPost]
    [EnableRateLimiting(RateLimits.Vouchers)]
    public async Task<IActionResult> Save([FromBody] SaveVoucherRequest request, CancellationToken ct)
    {
        var result = await save.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
