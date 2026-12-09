using System.Collections.Concurrent;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Stands in for SignalR live updates: keeps every event so tests can see who was sent what.</summary>
public sealed class CapturingLiveUpdates : ILiveUpdates
{
    private readonly ConcurrentQueue<(string UserId, string EventName, object Payload)> _sent = new();

    public IReadOnlyList<T> SentTo<T>(string userId, string eventName) =>
        _sent.Where(e => e.UserId == userId && e.EventName == eventName).Select(e => e.Payload).OfType<T>().ToList();

    public Task SendToUserAsync(string userId, string eventName, object payload, CancellationToken ct = default)
    {
        _sent.Enqueue((userId, eventName, payload));
        return Task.CompletedTask;
    }
}
