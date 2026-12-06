using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TailorFit.Modules.Payments.Application;

namespace TailorFit.Modules.Payments.Infrastructure;

/// <summary>
/// Paystack (https://paystack.com/docs): hosted checkout via /transaction/initialize, confirmation via
/// /transaction/verify/:reference, and webhooks signed with HMAC-SHA512 of the raw body using the secret key
/// (x-paystack-signature). The secret key never leaves the server.
/// </summary>
internal sealed class PaystackProvider(IHttpClientFactory httpFactory, IConfiguration config, ILogger<PaystackProvider> logger) : IPaymentProvider
{
    public const string HttpClientName = "paystack";
    public const string SignatureHeader = "x-paystack-signature";

    private readonly string? _secretKey = config["PAYSTACK_SECRET_KEY"];
    private readonly string _baseUrl = (config["PAYSTACK_BASE_URL"] ?? "https://api.paystack.co").TrimEnd('/');
    private readonly string? _callbackUrl = config["PAYMENT_CALLBACK_URL"];

    public string Name => "paystack";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_secretKey);

    public async Task<ProviderCheckout?> StartCheckoutAsync(ProviderCheckoutRequest request, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["email"] = request.Email,
            ["amount"] = request.AmountMinor.ToString(CultureInfo.InvariantCulture),
            ["currency"] = request.Currency,
            ["reference"] = request.Reference,
            ["metadata"] = JsonSerializer.Serialize(new { order_id = request.OrderId })
        };
        if (!string.IsNullOrWhiteSpace(_callbackUrl)) body["callback_url"] = _callbackUrl;

        try
        {
            using var response = await Client().PostAsJsonAsync($"{_baseUrl}/transaction/initialize", body, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Paystack initialize returned {Status} for {Reference}", (int)response.StatusCode, request.Reference);
                return null;
            }

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!json.RootElement.TryGetProperty("data", out var data)) return null;
            var url = Text(data, "authorization_url");
            return string.IsNullOrWhiteSpace(url) ? null : new ProviderCheckout(url, Text(data, "access_code"));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Paystack initialize failed for {Reference}", request.Reference);
            return null;
        }
    }

    public async Task<ProviderTransaction?> VerifyAsync(string reference, CancellationToken ct = default)
    {
        try
        {
            using var response = await Client().GetAsync($"{_baseUrl}/transaction/verify/{Uri.EscapeDataString(reference)}", ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Paystack verify returned {Status} for {Reference}", (int)response.StatusCode, reference);
                return null;
            }

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return null;
            if (!string.Equals(Text(data, "reference"), reference, StringComparison.Ordinal)) return null;

            var status = Text(data, "status") ?? "unknown";
            var amount = data.TryGetProperty("amount", out var a) && a.TryGetInt64(out var minor) ? minor : -1;
            var paidAt = DateTimeOffset.TryParse(Text(data, "paid_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var p)
                ? p : (DateTimeOffset?)null;
            var id = data.TryGetProperty("id", out var idElement) ? idElement.ToString() : null;

            return new ProviderTransaction(
                reference,
                Succeeded: status == "success",
                Failed: status is "failed" or "reversed",
                status,
                amount,
                (Text(data, "currency") ?? string.Empty).ToUpperInvariant(),
                id,
                paidAt);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Paystack verify failed for {Reference}", reference);
            return null;
        }
    }

    public bool IsValidWebhook(ReadOnlySpan<byte> rawBody, string? signature)
    {
        if (!IsConfigured || string.IsNullOrWhiteSpace(signature)) return false;

        Span<byte> expected = stackalloc byte[HMACSHA512.HashSizeInBytes];
        HMACSHA512.HashData(Encoding.UTF8.GetBytes(_secretKey!), rawBody, expected);

        byte[] provided;
        try
        {
            provided = Convert.FromHexString(signature.Trim());
        }
        catch (FormatException)
        {
            return false;
        }
        return CryptographicOperations.FixedTimeEquals(expected, provided);
    }

    public ProviderWebhookEvent? ReadWebhook(ReadOnlySpan<byte> rawBody)
    {
        try
        {
            var reader = new Utf8JsonReader(rawBody);
            using var json = JsonDocument.ParseValue(ref reader);
            var type = Text(json.RootElement, "event");
            if (type is null) return null;
            var reference = json.RootElement.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                ? Text(data, "reference") : null;
            return new ProviderWebhookEvent(type, reference, type == "charge.success");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private HttpClient Client()
    {
        var client = httpFactory.CreateClient(HttpClientName);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", _secretKey);
        return client;
    }

    private static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
}
