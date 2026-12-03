namespace TailorFit.Modules.Notification.Contracts;

/// <summary>
/// Sends one email to one address, without an in-app notification (for example a password reset link).
/// Content may contain secrets, so it is never stored or logged.
/// </summary>
public interface ITransactionalEmail
{
    bool IsConfigured { get; }
    Task SendAsync(string to, string subject, string text, CancellationToken ct = default);
}
