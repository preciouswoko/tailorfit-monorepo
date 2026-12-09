namespace TailorFit.Modules.Notification.Contracts;

/// <summary>
/// Short-lived real-time events that are not notifications (nothing is stored or pushed), such as a rider's position
/// on a live map. Sent only to the user's own SignalR group, which the hub derives from the JWT, never from the client.
/// </summary>
public interface ILiveUpdates
{
    Task SendToUserAsync(string userId, string eventName, object payload, CancellationToken ct = default);
}
