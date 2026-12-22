namespace TailorFit.Modules.Notification.Contracts;

/// <summary>
/// Sends one email to one address, without an in-app notification (for example a password reset link).
/// Content may contain secrets, so it is never stored or logged.
/// </summary>
public interface ITransactionalEmail
{
    bool IsConfigured { get; }
    Task SendAsync(string to, string subject, string text, CancellationToken ct = default);

    /// <summary>Sends an email and returns <c>true</c> only when the provider accepted it.</summary>
    async Task<bool> TrySendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        await SendAsync(to, subject, text, ct);
        return true;
    }
}
