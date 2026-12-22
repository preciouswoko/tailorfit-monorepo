using System.Net;
using System.Net.Mail;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

/// <summary>
/// Plain SMTP delivery for environments without a Resend sending domain (T44b free-tier staging), for example
/// Gmail with an app password or Brevo's free relay. Uses STARTTLS on port 587; implicit TLS on 465 isn't supported.
/// Used only when RESEND_API_KEY is empty and SMTP_HOST is set (see <see cref="NotificationModule"/>).
/// </summary>
internal sealed class SmtpEmailChannel(IConfiguration config, ILogger<SmtpEmailChannel> logger) : IEmailChannel
{
    private readonly string? _host = config["SMTP_HOST"];
    private readonly int _port = int.TryParse(config["SMTP_PORT"], out var port) && port > 0 ? port : 587;
    private readonly string? _username = config["SMTP_USERNAME"];
    private readonly string? _password = config["SMTP_PASSWORD"];
    private readonly string? _from = config["SMTP_FROM_EMAIL"];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_host) && !string.IsNullOrWhiteSpace(_from);

    public async Task SendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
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
                Timeout = 10_000
            };
            if (!string.IsNullOrWhiteSpace(_username))
                client.Credentials = new NetworkCredential(_username, _password);

            await client.SendMailAsync(message, ct);
        }
        catch (Exception ex) when (ex is SmtpException or FormatException or InvalidOperationException
                                       || (ex is TaskCanceledException or OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning("SMTP email delivery failed: {ErrorType}", ex.GetType().Name);
        }
    }
}
