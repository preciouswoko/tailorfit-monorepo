using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

internal sealed class ResendEmailChannel(IHttpClientFactory httpFactory, IConfiguration config, ILogger<ResendEmailChannel> logger)
    : IEmailChannel
{
    private const string Endpoint = "https://api.resend.com/emails";
    private static readonly TimeSpan SendTimeout = TimeSpan.FromSeconds(10);

    private readonly string? _apiKey = config["RESEND_API_KEY"];
    private readonly string _from = config["RESEND_FROM_EMAIL"] ?? "TailorFit <notifications@tailorfit.app>";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public Task SendAsync(string to, string subject, string text, CancellationToken ct = default) =>
        TrySendAsync(to, subject, text, ct);

    public async Task<bool> TrySendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        if (!IsConfigured) return false;
        try
        {
            var client = httpFactory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            var json = JsonSerializer.Serialize(new { from = _from, to = new[] { to }, subject, text });

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(SendTimeout);

            using var response = await client.PostAsync(Endpoint, new StringContent(json, Encoding.UTF8, "application/json"), timeoutCts.Token);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Resend email failed with status {Status}", response.StatusCode);
                return false;
            }
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException or OperationCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Resend email delivery failed");
            return false;
        }
    }
}
