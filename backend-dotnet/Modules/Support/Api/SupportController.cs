using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Support.Application;
using TailorFit.Modules.Support.Contracts;

namespace TailorFit.Modules.Support.Api;

[ApiController]
[Authorize]
[Route("api/support/tickets")]
public sealed class SupportController(ListTickets listTickets, OpenTicket openTicket, ResolveTicket resolveTicket, ReopenTicket reopenTicket) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = AdminPolicies.SupportWhenAdmin)]
    public async Task<ActionResult<IReadOnlyList<TicketResponse>>> List([FromQuery] string? role, CancellationToken ct) =>
        Ok(await listTickets.HandleAsync(User.UserId()!, User.IsInRole("Admin"), role, ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateTicketRequest request, CancellationToken ct)
    {
        var result = await openTicket.HandleAsync(User.UserId()!, User.RoleOrDefault(), request, ct);
        return result.IsSuccess ? Created($"/api/support/tickets/{result.Value!.Id}", result.Value) : result.Error!.ToActionResult();
    }

    [Authorize(Policy = AdminPolicies.Support)]
    [HttpPost("{ticketId}/resolve")]
    public async Task<IActionResult> Resolve(string ticketId, [FromBody] ResolveTicketRequest request, CancellationToken ct)
    {
        var result = await resolveTicket.HandleAsync(User.UserId()!, ticketId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{ticketId}/reopen")]
    [Authorize(Policy = AdminPolicies.SupportWhenAdmin)]
    public async Task<IActionResult> Reopen(string ticketId, [FromBody] ReopenTicketRequest request, CancellationToken ct)
    {
        var result = await reopenTicket.HandleAsync(User.UserId()!, User.IsInRole("Admin"), ticketId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>The admin support desk (T26). Tickets are resolved through <c>POST /api/support/tickets/{id}/resolve</c>.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Support)]
[Route("api/admin/support/tickets")]
public sealed class AdminSupportController(SearchTickets searchTickets, GetAdminTicket get) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] string? status, [FromQuery] string? role, [FromQuery] string? orderId, [FromQuery] string? search,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await searchTickets.HandleAsync(status, role, orderId, search, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{ticketId}")]
    public async Task<IActionResult> Get(string ticketId, CancellationToken ct)
    {
        var result = await get.HandleAsync(ticketId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
