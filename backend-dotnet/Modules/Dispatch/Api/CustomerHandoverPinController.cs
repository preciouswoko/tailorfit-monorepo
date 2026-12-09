using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Dispatch.Application;
using TailorFit.Modules.Dispatch.Contracts;

namespace TailorFit.Modules.Dispatch.Api;

/// <summary>The signed-in customer turns the PIN for their own handovers on or off. The customer is always the caller from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/customers/me/handover-pin")]
public sealed class CustomerHandoverPinController(GetMyHandoverPin get, SetMyHandoverPin set) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await get.HandleAsync(User.UserId()!, ct));

    [HttpPut]
    public async Task<IActionResult> Put([FromBody] HandoverPinSettingRequest request, CancellationToken ct)
    {
        var result = await set.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
