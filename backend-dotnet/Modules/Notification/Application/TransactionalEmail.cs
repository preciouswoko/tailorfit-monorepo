using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Notification.Application;

/// <summary>Exposes the email channel to other modules through <see cref="ITransactionalEmail"/>.</summary>
public sealed class TransactionalEmail(IEmailChannel email) : ITransactionalEmail
{
    public bool IsConfigured => email.IsConfigured;

    public Task SendAsync(string to, string subject, string text, CancellationToken ct = default) =>
        email.SendAsync(to, subject, text, ct);

    public Task<bool> TrySendAsync(string to, string subject, string text, CancellationToken ct = default) =>
        email.TrySendAsync(to, subject, text, ct);
}
