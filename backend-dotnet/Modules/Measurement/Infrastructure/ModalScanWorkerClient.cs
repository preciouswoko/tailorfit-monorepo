using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TailorFit.Modules.Measurement.Application;

namespace TailorFit.Modules.Measurement.Infrastructure;

internal sealed class ModalScanWorkerClient(IHttpClientFactory httpFactory, IConfiguration config) : IScanWorkerClient
{
    private readonly string? _endpoint = config["MODAL_SCAN_ENDPOINT"];
    private readonly string? _token = config["MODAL_API_TOKEN"];
    private readonly string _apiPublicUrl = config["API_PUBLIC_URL"] ?? "http://api:8080";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_endpoint);

    public async Task<int?> DispatchAsync(ScanWorkRequest request, CancellationToken ct = default)
    {
        var client = httpFactory.CreateClient();

        var body = JsonSerializer.Serialize(new
        {
            scan_id = request.ScanId,
            user_id = request.UserId,
            height_cm = request.HeightCm,
            weight_kg = request.WeightKg,
            front_image_url = request.FrontImageUrl,
            side_image_url = request.SideImageUrl,
            callback_url = $"{_apiPublicUrl.TrimEnd('/')}/api/scans/{request.ScanId}/complete"
        });

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, _endpoint)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            };
            if (!string.IsNullOrWhiteSpace(_token))
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);

            var activity = Activity.Current;
            if (activity?.Id is { Length: > 0 } traceparent && activity.IdFormat == ActivityIdFormat.W3C)
            {
                message.Headers.TryAddWithoutValidation("traceparent", traceparent);
                if (!string.IsNullOrWhiteSpace(activity.TraceStateString))
                    message.Headers.TryAddWithoutValidation("tracestate", activity.TraceStateString);
            }

            using var response = await client.SendAsync(message, ct);
            return response.IsSuccessStatusCode ? null : (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return 503;
        }
    }
}
