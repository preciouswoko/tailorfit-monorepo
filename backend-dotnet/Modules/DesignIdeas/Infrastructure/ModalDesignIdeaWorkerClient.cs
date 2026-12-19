using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.DesignIdeas.Application;
using TailorFit.Modules.DesignIdeas.Domain;

namespace TailorFit.Modules.DesignIdeas.Infrastructure;

/// <summary>
/// Calls the design ideas worker on Modal (services-python/modal_design_ideas.py). MODAL_DESIGN_IDEAS_ENDPOINT turns
/// fabric analysis on; DESIGN_CONCEPTS_ENABLED=true also asks for FLUX.1 [schnell] concept images (GPU time is paid),
/// DESIGN_CONCEPTS_PER_IDEA of them (default and maximum 4).
/// </summary>
internal sealed class ModalDesignIdeaWorkerClient(IHttpClientFactory httpFactory, IConfiguration config) : IDesignIdeaWorker
{
    public const string HttpClientName = "modal-design-ideas";

    private readonly string? _endpoint = config["MODAL_DESIGN_IDEAS_ENDPOINT"];
    private readonly string? _token = config["MODAL_API_TOKEN"];
    private readonly string _apiPublicUrl = config["API_PUBLIC_URL"] ?? "http://api:8080";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_endpoint);

    public int ConceptsPerIdea { get; } = ReadConcepts(config);

    public async Task<int?> DispatchAsync(DesignIdeaWorkRequest request, CancellationToken ct = default)
    {
        var client = httpFactory.CreateClient(HttpClientName);
        using var message = new HttpRequestMessage(HttpMethod.Post, _endpoint);
        if (!string.IsNullOrWhiteSpace(_token))
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        message.Content = new StringContent(JsonSerializer.Serialize(new
        {
            idea_id = request.IdeaId,
            fabric_image_url = request.FabricImageUrl,
            garment = request.Garment,
            details = request.Details,
            concept_uploads = request.ConceptUploads.Select(u => new { slot = u.Slot, upload_url = u.UploadUrl }),
            callback_url = $"{_apiPublicUrl.TrimEnd('/')}/api/design-ideas/{request.IdeaId}/complete"
        }), Encoding.UTF8, "application/json");

        try
        {
            using var response = await client.SendAsync(message, ct);
            return response.IsSuccessStatusCode ? null : (int)response.StatusCode;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !ct.IsCancellationRequested))
        {
            return 503;
        }
    }

    private static int ReadConcepts(IConfiguration config)
    {
        if (!bool.TryParse(config["DESIGN_CONCEPTS_ENABLED"], out var enabled) || !enabled) return 0;
        return int.TryParse(config["DESIGN_CONCEPTS_PER_IDEA"], out var count)
            ? Math.Clamp(count, 1, DesignIdea.MaxConcepts)
            : DesignIdea.MaxConcepts;
    }
}

/// <summary>Same secret and scheme as the body-scan worker: HMAC-SHA256 over "{timestamp}.{body}", 5-minute window.</summary>
internal sealed class DesignIdeaCallbackVerifier(IConfiguration config) : IDesignIdeaCallbackVerifier
{
    private readonly string? _secret = config["MODAL_WEBHOOK_HMAC_SECRET"];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_secret);

    public bool Verify(string? timestamp, string? signature, string rawBody) =>
        IsConfigured && HmacVerifier.Verify(timestamp, signature, rawBody, _secret!);
}
