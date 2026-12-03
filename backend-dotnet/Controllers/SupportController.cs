using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TailorFit.Api.Data;
using TailorFit.Api.Models;
using TailorFit.Api.Services;

namespace TailorFit.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/support/tickets")]
public class SupportController : ControllerBase
{
    private readonly TailorFitDbContext _db;
    private readonly INotificationService _notifications;

    public SupportController(TailorFitDbContext db, INotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    [HttpGet]
    public async Task<ActionResult<IEnumerable<SupportTicket>>> List([FromQuery] string? role = null)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var isAdmin = User.IsInRole("Admin");

        var query = _db.SupportTickets.AsNoTracking();
        if (!isAdmin)
            query = query.Where(t => t.UserId == userId);
        else if (!string.IsNullOrWhiteSpace(role))
            query = query.Where(t => t.Role.ToLower() == role.ToLower());

        return Ok(await query.OrderByDescending(t => t.CreatedAtUtc).Take(100).ToListAsync());
    }

    [HttpPost]
    public async Task<ActionResult<SupportTicket>> Create([FromBody] CreateTicketRequest req)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var userRole = User.FindFirstValue(ClaimTypes.Role) ?? "Customer";

        var ticket = new SupportTicket
        {
            UserId = userId,
            Role = userRole,
            OrderId = req.OrderId,
            Subject = req.Subject,
            Description = req.Description
        };
        _db.SupportTickets.Add(ticket);
        await _db.SaveChangesAsync();

        await _notifications.NotifyRoleAsync("Admin", $"New {userRole} Ticket ({ticket.Id})", req.Subject);
        return Created($"/api/support/tickets/{ticket.Id}", ticket);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("{ticketId}/resolve")]
    public async Task<IActionResult> Resolve(string ticketId, [FromBody] ResolveTicketRequest req)
    {
        var ticket = await _db.SupportTickets.FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return NotFound();

        ticket.Status = "Resolved";
        ticket.ResolutionNote = $"{req.Action}: {req.ResolutionNote}";
        await _db.SaveChangesAsync();

        await _notifications.NotifyUserAsync(ticket.UserId, ticket.Role, $"Support Ticket {ticket.Id} Resolved", ticket.ResolutionNote, sendEmail: true);
        return Ok(ticket);
    }
}
