using System.Globalization;
using System.Net;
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
/// (x-paystack-signature). Payouts use Transfers: /bank, /bank/resolve, /transferrecipient, /transfer and
/// /transfer/verify/:reference (Transfer OTP must be off in the dashboard for automatic payouts). Refunds use /refund.
/// Premium (T25) uses Plans and Subscriptions: /plan, /transaction/initialize with a plan, /subscription,
/// /subscription/:code, /subscription/disable and /subscription/:code/manage/link.
/// The secret key never leaves the server.
/// </summary>
internal sealed class PaystackProvider(IHttpClientFactory httpFactory, IConfiguration config, ILogger<PaystackProvider> logger)
    : IPaymentProvider, IPayoutProvider, ISubscriptionProvider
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
                return response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound
                    ? ProviderTransaction.NotFound(reference)
                    : null;
            }

            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (!json.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object) return null;
            if (!string.Equals(Text(data, "reference"), reference, StringComparison.Ordinal)) return null;

            var status = Text(data, "status") ?? "unknown";
            var amount = data.TryGetProperty("amount", out var a) && a.TryGetInt64(out var minor) ? minor : -1;
            var paidAt = DateTimeOffset.TryParse(Text(data, "paid_at"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var p)
                ? p : (DateTimeOffset?)null;
            var id = data.TryGetProperty("id", out var idElement) ? idElement.ToString() : null;
            var customer = data.TryGetProperty("customer", out var c) && c.ValueKind == JsonValueKind.Object ? c : (JsonElement?)null;
            var metadataUserId = PremiumMetadataUserId(data);

            return new ProviderTransaction(
                reference,
                Succeeded: status == "success",
                Failed: status is "failed" or "reversed",
                status,
                amount,
                (Text(data, "currency") ?? string.Empty).ToUpperInvariant(),
                id,
                paidAt,
                PlanCode(data),
                Text(customer, "customer_code"),
                customer is { } cu && cu.TryGetProperty("id", out var customerId) ? customerId.ToString() : null,
                IsNotFound: false,
                MetadataUserId: metadataUserId);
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
            if (type.StartsWith("transfer.", StringComparison.Ordinal))
                return new ProviderWebhookEvent(type, reference, false, IsTransfer: true);
            if (type.StartsWith("refund.", StringComparison.Ordinal))
            {
                var paymentReference = Text(data, "transaction_reference")
                    ?? (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("transaction", out var t) ? Text(t, "reference") : null);
                var refundId = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("id", out var rid) ? rid.ToString() : null;
                return new ProviderWebhookEvent(type, paymentReference, false, IsRefund: true, ProviderRefundId: refundId);
            }
            if (type.StartsWith("subscription.", StringComparison.Ordinal) || type.StartsWith("invoice.", StringComparison.Ordinal))
            {
                var code = Text(data, "subscription_code")
                    ?? (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("subscription", out var sub) ? Text(sub, "subscription_code") : null);
                return string.IsNullOrWhiteSpace(code) ? new ProviderWebhookEvent(type, null, false) : new ProviderWebhookEvent(type, null, false, SubscriptionCode: code);
            }
            return new ProviderWebhookEvent(type, reference, type == "charge.success");
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<ProviderBank>?> ListBanksAsync(string currency, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get, $"/bank?currency={Uri.EscapeDataString(currency)}&perPage=100", null, ct);
        if (status != HttpStatusCode.OK || data is not { ValueKind: JsonValueKind.Array } banks) return null;
        return banks.EnumerateArray()
            .Where(b => !(b.TryGetProperty("active", out var active) && active.ValueKind == JsonValueKind.False))
            .Select(b => (Code: Text(b, "code"), Name: Text(b, "name")))
            .Where(b => !string.IsNullOrWhiteSpace(b.Code) && !string.IsNullOrWhiteSpace(b.Name))
            .Select(b => new ProviderBank(b.Code!, b.Name!))
            .DistinctBy(b => b.Code)
            .ToList();
    }

    public async Task<ProviderAccountLookup> ResolveAccountAsync(string accountNumber, string bankCode, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get,
            $"/bank/resolve?account_number={Uri.EscapeDataString(accountNumber)}&bank_code={Uri.EscapeDataString(bankCode)}", null, ct);
        return status switch
        {
            HttpStatusCode.OK when Text(data, "account_name") is { Length: > 0 } name => new ProviderAccountLookup(ProviderOutcome.Succeeded, name.Trim()),
            HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity => new ProviderAccountLookup(ProviderOutcome.Failed, null),
            _ => new ProviderAccountLookup(ProviderOutcome.Unreachable, null)
        };
    }

    public async Task<string?> CreateRecipientAsync(
        string accountName, string accountNumber, string bankCode, string currency, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Post, "/transferrecipient", new Dictionary<string, object?>
        {
            ["type"] = "nuban",
            ["name"] = accountName,
            ["account_number"] = accountNumber,
            ["bank_code"] = bankCode,
            ["currency"] = currency
        }, ct);
        return status is HttpStatusCode.OK or HttpStatusCode.Created ? Text(data, "recipient_code") : null;
    }

    public async Task<ProviderTransferResult> TransferAsync(ProviderTransferRequest request, CancellationToken ct = default)
    {
        var (status, data, message) = await SendWithMessageAsync(HttpMethod.Post, "/transfer", new Dictionary<string, object?>
        {
            ["source"] = "balance",
            ["amount"] = request.AmountMinor,
            ["recipient"] = request.RecipientCode,
            ["reference"] = request.Reference,
            ["reason"] = request.Reason,
            ["currency"] = request.Currency
        }, ct);
        return status switch
        {
            HttpStatusCode.OK or HttpStatusCode.Created => TransferResult(data),
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity =>
                new ProviderTransferResult(ProviderOutcome.Failed, null, message ?? "Paystack refused the transfer."),
            _ => new ProviderTransferResult(ProviderOutcome.Unreachable, null, null)
        };
    }

    public async Task<ProviderTransferResult> VerifyTransferAsync(string reference, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get, $"/transfer/verify/{Uri.EscapeDataString(reference)}", null, ct);
        return status switch
        {
            HttpStatusCode.OK when Text(data, "reference") == reference => TransferResult(data),
            HttpStatusCode.NotFound or HttpStatusCode.BadRequest => new ProviderTransferResult(ProviderOutcome.NotFound, null, null),
            _ => new ProviderTransferResult(ProviderOutcome.Unreachable, null, null)
        };
    }

    public async Task<ProviderRefundResult> RefundAsync(ProviderRefundRequest request, CancellationToken ct = default)
    {
        var (status, data, message) = await SendWithMessageAsync(HttpMethod.Post, "/refund", new Dictionary<string, object?>
        {
            ["transaction"] = request.PaymentReference,
            ["amount"] = request.AmountMinor,
            ["currency"] = request.Currency,
            ["merchant_note"] = request.Note
        }, ct);
        return status switch
        {
            HttpStatusCode.OK or HttpStatusCode.Created => RefundResult(data),
            HttpStatusCode.BadRequest or HttpStatusCode.UnprocessableEntity =>
                new ProviderRefundResult(ProviderOutcome.Failed, null, message ?? "Paystack refused the refund."),
            _ => new ProviderRefundResult(ProviderOutcome.Unreachable, null, null)
        };
    }

    public async Task<ProviderRefundResult> GetRefundAsync(string providerRefundId, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get, $"/refund/{Uri.EscapeDataString(providerRefundId)}", null, ct);
        return status switch
        {
            HttpStatusCode.OK => RefundResult(data),
            HttpStatusCode.NotFound => new ProviderRefundResult(ProviderOutcome.NotFound, providerRefundId, "Paystack has no such refund."),
            _ => new ProviderRefundResult(ProviderOutcome.Unreachable, providerRefundId, null)
        };
    }

    public async Task<string?> CreateMonthlyPlanAsync(string name, long amountMinor, string currency, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Post, "/plan", new Dictionary<string, object?>
        {
            ["name"] = name,
            ["amount"] = amountMinor,
            ["interval"] = "monthly",
            ["currency"] = currency
        }, ct);
        return status is HttpStatusCode.OK or HttpStatusCode.Created ? Text(data, "plan_code") : null;
    }

    public async Task<ProviderCheckout?> StartSubscriptionCheckoutAsync(ProviderSubscriptionCheckoutRequest request, CancellationToken ct = default)
    {
        var body = new Dictionary<string, object?>
        {
            ["email"] = request.Email,
            ["amount"] = request.AmountMinor.ToString(CultureInfo.InvariantCulture),
            ["currency"] = request.Currency,
            ["reference"] = request.Reference,
            ["plan"] = request.PlanCode,
            ["metadata"] = JsonSerializer.Serialize(new { purpose = "premium", user_id = request.UserId })
        };
        if (!string.IsNullOrWhiteSpace(_callbackUrl)) body["callback_url"] = _callbackUrl;

        var (status, data) = await SendAsync(HttpMethod.Post, "/transaction/initialize", body, ct);
        if (status != HttpStatusCode.OK) return null;
        var url = Text(data, "authorization_url");
        return string.IsNullOrWhiteSpace(url) ? null : new ProviderCheckout(url, Text(data, "access_code"));
    }

    public async Task<ProviderSubscriptionLookup> FindSubscriptionAsync(string subscriptionCode, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get, $"/subscription/{Uri.EscapeDataString(subscriptionCode)}", null, ct);
        return status switch
        {
            HttpStatusCode.OK when Subscription(data) is { } s && s.Code == subscriptionCode => new ProviderSubscriptionLookup(ProviderOutcome.Succeeded, s),
            HttpStatusCode.NotFound or HttpStatusCode.BadRequest => new ProviderSubscriptionLookup(ProviderOutcome.NotFound, null),
            _ => new ProviderSubscriptionLookup(ProviderOutcome.Unreachable, null)
        };
    }

    public async Task<IReadOnlyList<ProviderSubscription>?> ListCustomerSubscriptionsAsync(string customerId, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get, $"/subscription?customer={Uri.EscapeDataString(customerId)}&perPage=50", null, ct);
        if (status != HttpStatusCode.OK || data is not { ValueKind: JsonValueKind.Array } items) return null;
        return items.EnumerateArray().Select(i => Subscription(i)).OfType<ProviderSubscription>()
            .OrderByDescending(s => s.CreatedAtUtc ?? DateTimeOffset.MinValue).ToList();
    }

    public async Task<ProviderOutcome> DisableSubscriptionAsync(string subscriptionCode, string emailToken, CancellationToken ct = default)
    {
        var (status, _) = await SendAsync(HttpMethod.Post, "/subscription/disable", new Dictionary<string, object?>
        {
            ["code"] = subscriptionCode,
            ["token"] = emailToken
        }, ct);
        return status switch
        {
            HttpStatusCode.OK or HttpStatusCode.Created => ProviderOutcome.Succeeded,
            HttpStatusCode.BadRequest or HttpStatusCode.NotFound or HttpStatusCode.UnprocessableEntity => ProviderOutcome.Failed,
            _ => ProviderOutcome.Unreachable
        };
    }

    public async Task<string?> ManageLinkAsync(string subscriptionCode, CancellationToken ct = default)
    {
        var (status, data) = await SendAsync(HttpMethod.Get, $"/subscription/{Uri.EscapeDataString(subscriptionCode)}/manage/link", null, ct);
        return status == HttpStatusCode.OK ? Text(data, "link") : null;
    }

    private static ProviderSubscription? Subscription(JsonElement? data)
    {
        if (data is not { ValueKind: JsonValueKind.Object } d) return null;
        var code = Text(d, "subscription_code");
        var status = Text(d, "status");
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(status)) return null;
        var customer = d.TryGetProperty("customer", out var c) && c.ValueKind == JsonValueKind.Object ? c : (JsonElement?)null;
        return new ProviderSubscription(
            code,
            status,
            PlanCode(d),
            Text(d, "email_token"),
            Date(Text(d, "next_payment_date")),
            Text(customer, "customer_code"),
            customer is { } cu && cu.TryGetProperty("id", out var id) ? id.ToString() : null,
            Date(Text(d, "createdAt")));
    }

    /// <summary>The plan code, whether "plan" is a code, a plan object, or empty with "plan_object" beside it.</summary>
    private static string? PlanCode(JsonElement data)
    {
        if (data.TryGetProperty("plan", out var plan))
        {
            if (plan.ValueKind == JsonValueKind.String && plan.GetString() is { Length: > 0 } code) return code;
            if (plan.ValueKind == JsonValueKind.Object && Text(plan, "plan_code") is { Length: > 0 } inner) return inner;
        }
        return data.TryGetProperty("plan_object", out var obj) && obj.ValueKind == JsonValueKind.Object ? Text(obj, "plan_code") : null;
    }

    /// <summary>Extracts user_id from Premium checkout metadata when Paystack returns metadata as an object or JSON string.</summary>
    private static string? PremiumMetadataUserId(JsonElement data)
    {
        if (!data.TryGetProperty("metadata", out var meta)) return null;
        if (meta.ValueKind == JsonValueKind.Object)
            return Text(meta, "purpose") == "premium" ? Text(meta, "user_id") : null;
        if (meta.ValueKind == JsonValueKind.String && meta.GetString() is { Length: > 0 } raw)
        {
            try
            {
                using var parsed = JsonDocument.Parse(raw);
                return Text(parsed.RootElement, "purpose") == "premium" ? Text(parsed.RootElement, "user_id") : null;
            }
            catch (JsonException)
            {
                return null;
            }
        }
        return null;
    }

    private static DateTimeOffset? Date(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var d) ? d : null;

    private static ProviderTransferResult TransferResult(JsonElement? data)
    {
        var status = Text(data, "status") ?? "unknown";
        var outcome = status switch
        {
            "success" => ProviderOutcome.Succeeded,
            "failed" or "reversed" or "abandoned" or "rejected" or "blocked" => ProviderOutcome.Failed,
            _ => ProviderOutcome.Pending
        };
        return new ProviderTransferResult(outcome, Text(data, "transfer_code"), outcome == ProviderOutcome.Failed ? $"Paystack reported the transfer as {status}." : null);
    }

    private static ProviderRefundResult RefundResult(JsonElement? data)
    {
        var status = Text(data, "status") ?? "unknown";
        var outcome = status switch
        {
            "processed" => ProviderOutcome.Succeeded,
            "failed" => ProviderOutcome.Failed,
            _ => ProviderOutcome.Pending
        };
        var id = data is { ValueKind: JsonValueKind.Object } d && d.TryGetProperty("id", out var idElement) ? idElement.ToString() : null;
        return new ProviderRefundResult(outcome, id, outcome == ProviderOutcome.Failed ? "Paystack reported the refund as failed." : null);
    }

    private async Task<(HttpStatusCode? Status, JsonElement? Data)> SendAsync(
        HttpMethod method, string path, object? body, CancellationToken ct)
    {
        var (status, data, _) = await SendWithMessageAsync(method, path, body, ct);
        return (status, data);
    }

    /// <summary>Calls Paystack and returns the HTTP status, the "data" element and Paystack's message. Null status: unreachable.</summary>
    private async Task<(HttpStatusCode? Status, JsonElement? Data, string? Message)> SendWithMessageAsync(
        HttpMethod method, string path, object? body, CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(method, $"{_baseUrl}{path}");
            if (body is not null) request.Content = JsonContent.Create(body);
            using var response = await Client().SendAsync(request, ct);
            var text = await response.Content.ReadAsStringAsync(ct);
            JsonElement? data = null;
            string? message = null;
            if (!string.IsNullOrWhiteSpace(text))
            {
                using var json = JsonDocument.Parse(text);
                if (json.RootElement.ValueKind == JsonValueKind.Object)
                {
                    if (json.RootElement.TryGetProperty("data", out var d)) data = d.Clone();
                    message = Text(json.RootElement, "message");
                }
            }
            if (!response.IsSuccessStatusCode)
                logger.LogWarning("Paystack {Method} {Path} returned {Status}", method, path.Split('?')[0], (int)response.StatusCode);
            return (response.StatusCode, data, message);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogWarning(ex, "Paystack {Method} {Path} failed", method, path.Split('?')[0]);
            return (null, null, null);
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

    private static string? Text(JsonElement? element, string property) => element is { } e ? Text(e, property) : null;
}
