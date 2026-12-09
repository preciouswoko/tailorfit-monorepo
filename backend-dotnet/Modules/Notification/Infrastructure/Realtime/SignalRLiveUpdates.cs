using Microsoft.AspNetCore.SignalR;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Infrastructure.Realtime;

internal sealed class SignalRLiveUpdates(IHubContext<TailorFitHub> hub) : ILiveUpdates
{
    public Task SendToUserAsync(string userId, string eventName, object payload, CancellationToken ct = default) =>
        hub.Clients.Group(TailorFitHub.UserGroup(userId)).SendAsync(eventName, payload, ct);
}
