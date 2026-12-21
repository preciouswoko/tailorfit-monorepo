using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;

namespace TailorFit.Modules.Payments.Api;

/// <summary>
/// Fabric damage: who held an order's fabric, and invoices to the tailor or rider at fault under the fabric liability
/// agreement. Admin only; every change is audit-logged.
/// </summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin")]
public sealed class AdminFabricInvoicesController(
    GetFabricCustody custody, IssueFabricInvoice issue, ListFabricInvoices list, RecordFabricInvoicePayment recordPayment,
    WaiveFabricInvoice waive) : ControllerBase
{
    [HttpGet("orders/{orderId}/fabric-custody")]
    public async Task<IActionResult> Custody(string orderId, CancellationToken ct)
    {
        var result = await custody.HandleAsync(orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("orders/{orderId}/fabric-invoices")]
    public async Task<IActionResult> Issue(string orderId, [FromBody] IssueFabricInvoiceRequest request, CancellationToken ct)
    {
        var result = await issue.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("fabric-invoices")]
    public async Task<IActionResult> List(
        [FromQuery] string? userId, [FromQuery] string? orderId, [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize,
        CancellationToken ct)
    {
        var result = await list.HandleAsync(userId, orderId, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("fabric-invoices/{invoiceId}/payments")]
    public async Task<IActionResult> RecordPayment(string invoiceId, [FromBody] RecordFabricInvoicePaymentRequest request, CancellationToken ct)
    {
        var result = await recordPayment.HandleAsync(User.UserId()!, invoiceId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("fabric-invoices/{invoiceId}/waive")]
    public async Task<IActionResult> Waive(string invoiceId, [FromBody] PayoutActionRequest request, CancellationToken ct)
    {
        var result = await waive.HandleAsync(User.UserId()!, invoiceId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
