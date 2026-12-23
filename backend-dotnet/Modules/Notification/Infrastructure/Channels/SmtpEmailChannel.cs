using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

/// <summary>
/// Plain SMTP delivery for environments without a Resend sending domain (T44b free-tier staging), for example
/// Gmail with an app password or Brevo's free relay. Uses STARTTLS on port 587; implicit TLS on 465 isn't supported.
/// Enforces a hard CancellationToken timeout (because <see cref="SmtpClient.Timeout"/> is ignored by
/// <see cref="SmtpClient.SendMailAsync(MailMessage, CancellationToken)"/>) and trips a short cooldown when outbound
/// SMTP is blocked by the host (e.g. Render free tier) so sign-in and notifications never hang.
/// </summary>
public sealed class SmtpEmailChannel(IConfiguration config, ILogger<SmtpEmailChannel> logger) : IEmailChannel
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan UnreachableCooldown = TimeSpan.FromMinutes(5);

    private readonly string? _host = config["SMTP_HOST"];
    private readonly int _port = int.TryParse(config["SMTP_PORT"], out var port) && port > 0 ? port : 587;
    private readonly string? _username = config["SMTP_USERNAME"];
    private readonly string? _password = config["SMTP_PASSWORD"];
    private readonly string? _from = config["SMTP_FROM_EMAIL"];

    private long _cooldownUntilUtcTicks;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_host) && !string.IsNullOrWhiteSpace(_from);

    public Task SendAsync(string to, string subject, string text, CancellationToken ct = default) =>
        TrySendAsync(to, subject, text, ct);

    public async Task<bool> TrySendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        if (!IsConfigured) return false;

        var nowTicks = DateTimeOffset.UtcNow.Ticks;
        if (Interlocked.Read(ref _cooldownUntilUtcTicks) > nowTicks)
        {
            logger.LogWarning("SMTP email skipped: outbound SMTP is in cooldown after recent connection timeout/failure.");
            return false;
        }

        try
        {
            using var message = new MailMessage(new MailAddress(_from!), new MailAddress(to))
            {
                Subject = subject,
                Body = text,
                IsBodyHtml = false
            };
            using var client = new SmtpClient(_host!, _port)
            {
                EnableSsl = true,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                Timeout = (int)SendTimeout.TotalMilliseconds
            };
            if (!string.IsNullOrWhiteSpace(_username))
                client.Credentials = new NetworkCredential(_username, _password);

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(SendTimeout);

            await client.SendMailAsync(message, timeoutCts.Token);
            Interlocked.Exchange(ref _cooldownUntilUtcTicks, 0);
            return true;
        }
        catch (Exception ex) when (ex is SmtpException or SocketException or FormatException or InvalidOperationException
                                       || (ex is TaskCanceledException or OperationCanceledException && !ct.IsCancellationRequested))
        {
            if (!MeansUnreachable(ex))
            {
                logger.LogWarning("SMTP email delivery failed ({ErrorType}).", ex.GetType().Name);
                return false;
            }

            var until = DateTimeOffset.UtcNow.Add(UnreachableCooldown).Ticks;
            Interlocked.Exchange(ref _cooldownUntilUtcTicks, until);
            logger.LogWarning("SMTP email delivery failed ({ErrorType}); pausing SMTP attempts for {Minutes}m.",
                ex.GetType().Name, UnreachableCooldown.TotalMinutes);
            return false;
        }
    }

    /// <summary>Only an unreachable server pauses all email. One bad or refused address must not stop everyone else's.</summary>
    public static bool MeansUnreachable(Exception ex) => ex switch
    {
        SmtpFailedRecipientException => false,
        SmtpException smtp => smtp.StatusCode is SmtpStatusCode.GeneralFailure or SmtpStatusCode.ServiceNotAvailable,
        SocketException or OperationCanceledException => true,
        _ => false
    };
}
