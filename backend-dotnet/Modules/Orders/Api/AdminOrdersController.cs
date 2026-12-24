using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Orders.Api;

/// <summary>
/// Operations look up any order (T26). Admins move orders through <c>POST /api/orders/{id}/transitions</c>, which
/// audit-logs every admin move.
/// </summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Orders)]
[Route("api/admin/orders")]
public sealed class AdminOrdersController(ListAdminOrders list, GetAdminOrder get, ChangeFabricReturn changeFabricReturn) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status, [FromQuery] string? group, [FromQuery] string? search,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(status, group, search, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{orderId}")]
    public async Task<IActionResult> Get(string orderId, CancellationToken ct)
    {
        var result = await get.HandleAsync(orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Pauses the tailor's payouts until the customer's fabric is collected, or closes the return. Audit-logged.</summary>
    [HttpPost("{orderId}/fabric-return")]
    public async Task<IActionResult> ChangeFabricReturn(string orderId, [FromBody] ChangeFabricReturnRequest request, CancellationToken ct)
    {
        var result = await changeFabricReturn.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
