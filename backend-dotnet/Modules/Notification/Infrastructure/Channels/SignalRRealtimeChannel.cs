using Microsoft.AspNetCore.SignalR;
using TailorFit.Modules.Notification.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Notification.Domain;
using TailorFit.Modules.Notification.Infrastructure.Realtime;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

internal sealed class SignalRRealtimeChannel(IHubContext<TailorFitHub> hub) : IRealtimeChannel
{
    private const string EventName = "NotificationReceived";

    public Task SendToRoleAsync(string targetRole, NotificationPayload payload, CancellationToken ct = default) =>
        TargetRoles.IsAll(targetRole)
            ? hub.Clients.All.SendAsync(EventName, payload, ct)
            : hub.Clients.Group(TailorFitHub.RoleGroup(targetRole)).SendAsync(EventName, payload, ct);

    public Task SendToUserAsync(string userId, NotificationPayload payload, CancellationToken ct = default) =>
        hub.Clients.Group(TailorFitHub.UserGroup(userId)).SendAsync(EventName, payload, ct);
}
