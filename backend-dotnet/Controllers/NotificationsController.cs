using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TailorFit.Api.Data;
using TailorFit.Api.Models;
using TailorFit.Api.Services;

namespace TailorFit.Api.Controllers;

[ApiController]
[Route("api/notifications")]
public class NotificationsController : ControllerBase
{
    private readonly TailorFitDbContext _db;
    private readonly INotificationService _notifications;

    public NotificationsController(TailorFitDbContext db, INotificationService notifications)
    {
        _db = db;
        _notifications = notifications;
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<IEnumerable<NotificationRecord>>> Mine()
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var role = User.FindFirstValue(ClaimTypes.Role) ?? "Customer";

        var items = await _db.Notifications.AsNoTracking()
            .Where(n => n.UserId == userId || (n.UserId == null && (n.TargetRole == "All" || n.TargetRole == role)))
            .OrderByDescending(n => n.CreatedAtUtc)
            .Take(50)
            .ToListAsync();

        return Ok(items);
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("broadcast")]
    public async Task<IActionResult> Broadcast([FromBody] BroadcastNotificationRequest request)
    {
        await _notifications.NotifyRoleAsync(request.TargetRole, request.Title, request.Body, request.SendEmail);
        return Ok(new { dispatched = true, request.TargetRole, request.Title });
    }
}
