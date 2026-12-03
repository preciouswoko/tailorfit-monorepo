using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace TailorFit.Modules.Notification.Infrastructure.Realtime;

/// <summary>Real-time hub. Groups come only from validated JWT claims, never from the client.</summary>
[Authorize]
public sealed class TailorFitHub : Hub
{
    public static string UserGroup(string userId) => $"user:{userId}";
    public static string RoleGroup(string role) => $"role:{role.ToLowerInvariant()}";

    public override async Task OnConnectedAsync()
    {
        var userId = Context.User?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = Context.User?.FindFirstValue(ClaimTypes.Role);

        if (!string.IsNullOrWhiteSpace(userId))
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));

        if (!string.IsNullOrWhiteSpace(role))
            await Groups.AddToGroupAsync(Context.ConnectionId, RoleGroup(role));

        await Clients.Caller.SendAsync("Connected", new { userId, role, connectedAt = DateTimeOffset.UtcNow });
        await base.OnConnectedAsync();
    }
}
