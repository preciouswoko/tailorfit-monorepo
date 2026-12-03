using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Api;

[ApiController]
[Route("api/notifications")]
public sealed class NotificationsController(
    ListMyNotifications listMine,
    MarkNotificationRead markRead,
    INotificationPublisher publisher) : ControllerBase
{
    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<IReadOnlyList<NotificationResponse>>> Mine(CancellationToken ct) =>
        Ok(await listMine.HandleAsync(User.UserId()!, User.RoleOrDefault(), ct));

    [Authorize]
    [HttpPost("{notificationId}/read")]
    public async Task<IActionResult> MarkRead(string notificationId, CancellationToken ct)
    {
        var result = await markRead.HandleAsync(User.UserId()!, User.RoleOrDefault(), notificationId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [Authorize(Roles = "Admin")]
    [HttpPost("broadcast")]
    public async Task<IActionResult> Broadcast([FromBody] BroadcastNotificationRequest request, CancellationToken ct)
    {
        await publisher.NotifyRoleAsync(request.TargetRole, request.Title, request.Body, request.SendEmail, ct);
        return Ok(new { dispatched = true, request.TargetRole, request.Title });
    }
}
