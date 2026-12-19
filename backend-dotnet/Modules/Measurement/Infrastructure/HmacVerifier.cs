using TailorFit.BuildingBlocks.Infrastructure.Security;

namespace TailorFit.Modules.Measurement.Infrastructure;

internal sealed class HmacWebhookSignatureVerifier(IConfiguration config) : Application.IWebhookSignatureVerifier
{
    private readonly string? _secret = config["MODAL_WEBHOOK_HMAC_SECRET"];

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_secret);

    public bool Verify(string? timestamp, string? signature, string rawBody) =>
        IsConfigured && HmacVerifier.Verify(timestamp, signature, rawBody, _secret!);
}
