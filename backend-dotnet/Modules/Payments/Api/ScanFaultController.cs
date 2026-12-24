using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;

namespace TailorFit.Modules.Payments.Api;

/// <summary>An admin records that a wrong body scan caused a remake, so the tailor isn't charged for its rider trips.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin/orders/{orderId}/scan-fault")]
public sealed class ScanFaultController(ConfirmScanFault confirm) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Confirm(string orderId, [FromBody] ConfirmScanFaultRequest request, CancellationToken ct)
    {
        var result = await confirm.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
