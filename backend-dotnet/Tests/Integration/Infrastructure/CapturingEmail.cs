using System.Collections.Concurrent;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>Stands in for Resend: keeps every email so tests can read reset links.</summary>
public sealed class CapturingEmail : ITransactionalEmail
{
    private readonly ConcurrentQueue<SentEmail> _sent = new();

    public bool IsConfigured => true;

    public IReadOnlyList<SentEmail> SentTo(string address) =>
        _sent.Where(e => e.To.Equals(address, StringComparison.OrdinalIgnoreCase)).ToList();

    public Task SendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        _sent.Enqueue(new SentEmail(to, subject, text));
        return Task.CompletedTask;
    }
}

public sealed record SentEmail(string To, string Subject, string Text);
