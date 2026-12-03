using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Support.Application;
using TailorFit.Modules.Support.Contracts;

namespace TailorFit.Modules.Support.Api;

[ApiController]
[Authorize]
[Route("api/support/tickets")]
public sealed class SupportController(ListTickets listTickets, OpenTicket openTicket, ResolveTicket resolveTicket) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TicketResponse>>> List([FromQuery] string? role, CancellationToken ct) =>
        Ok(await listTickets.HandleAsync(User.UserId()!, User.IsInRole("Admin"), role, ct));

    [HttpPost]
    public async Task<ActionResult<TicketResponse>> Create([FromBody] CreateTicketRequest request, CancellationToken ct)
    {
        var ticket = await openTicket.HandleAsync(User.UserId()!, User.RoleOrDefault(), request, ct);
        return Created($"/api/support/tickets/{ticket.Id}", ticket);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{ticketId}/resolve")]
    public async Task<IActionResult> Resolve(string ticketId, [FromBody] ResolveTicketRequest request, CancellationToken ct)
    {
        var result = await resolveTicket.HandleAsync(ticketId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
