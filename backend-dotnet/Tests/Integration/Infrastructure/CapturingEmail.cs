using System.Collections.Concurrent;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Stands in for Resend: keeps every email so tests can read reset links.</summary>
public sealed class CapturingEmail : ITransactionalEmail
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    private readonly ConcurrentDictionary<string, bool> _failing = new(StringComparer.OrdinalIgnoreCase);

    public bool IsConfigured => true;

    /// <summary>Makes delivery to one address fail, like a provider that is down.</summary>
    public void FailFor(string address) => _failing[address] = true;

    public async Task<bool> TrySendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        if (_failing.ContainsKey(to)) return false;
        await SendAsync(to, subject, text, ct);
        return true;
    }

    public IReadOnlyList<SentEmail> SentTo(string address) =>
        _sent.Where(e => e.To.Equals(address, StringComparison.OrdinalIgnoreCase)).ToList();

    public Task SendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        _sent.Enqueue(new SentEmail(to, subject, text));
        return Task.CompletedTask;
    }
}

public sealed record SentEmail(string To, string Subject, string Text);
