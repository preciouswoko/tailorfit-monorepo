using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TailorFit.Modules.Notification.Application;

namespace TailorFit.Modules.Notification.Infrastructure.Channels;

internal sealed class ResendEmailChannel(IHttpClientFactory httpFactory, IConfiguration config, ILogger<ResendEmailChannel> logger)
    : IEmailChannel
{
    private const string Endpoint = "https://api.resend.com/emails";
    private readonly string? _apiKey = config["RESEND_API_KEY"];
    private readonly string _from = config["RESEND_FROM_EMAIL"] ?? "TailorFit <notifications@tailorfit.app>";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_apiKey);

    public async Task SendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        try
        {
            var client = httpFactory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _apiKey);
            var json = JsonSerializer.Serialize(new { from = _from, to = new[] { to }, subject, text });

            using var response = await client.PostAsync(Endpoint, new StringContent(json, Encoding.UTF8, "application/json"), ct);
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("Resend email failed with status {Status}", response.StatusCode);
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "Resend email delivery failed");
        }
    }
}
