using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Stands in for api.paystack.co: /transaction/initialize records the reference, /transaction/verify reports what a
/// test set with <see cref="Complete"/>. Webhooks are signed with <see cref="SecretKey"/> exactly as Paystack signs them.
/// </summary>
public sealed class FakePaystack
{
    public const string SecretKey = "sk_test_integration_secret";

    private readonly ConcurrentDictionary<string, Transaction> _transactions = new();

    public int VerifyCalls;

    public sealed record Transaction(string Reference, string Email, long AmountMinor, string Currency, string Status);

    public Transaction? Find(string reference) => _transactions.GetValueOrDefault(reference);

    /// <summary>What Paystack will report for this reference from now on.</summary>
    public void Complete(string reference, string status = "success", long? amountMinor = null, string? currency = null)
    {
        var t = _transactions[reference];
        _transactions[reference] = t with { Status = status, AmountMinor = amountMinor ?? t.AmountMinor, Currency = currency ?? t.Currency };
    }

    public static string Sign(byte[] body) =>
        Convert.ToHexString(HMACSHA512.HashData(Encoding.UTF8.GetBytes(SecretKey), body)).ToLowerInvariant();

    /// <summary>A charge.success event body. The body itself is never trusted: the API always verifies with Paystack.</summary>
    public static byte[] ChargeSuccess(string reference, long amountMinor = 1) =>
        JsonSerializer.SerializeToUtf8Bytes(new { @event = "charge.success", data = new { reference, amount = amountMinor, currency = "NGN", status = "success" } });

    internal HttpResponseMessage Handle(HttpRequestMessage request, string? body)
    {
        if (request.Headers.Authorization?.Parameter != SecretKey) return Json(HttpStatusCode.Unauthorized, new { status = false });
        var path = request.RequestUri!.AbsolutePath;

        if (request.Method == HttpMethod.Post && path == "/transaction/initialize")
        {
            using var json = JsonDocument.Parse(body!);
            var root = json.RootElement;
            var reference = root.GetProperty("reference").GetString()!;
            _transactions[reference] = new Transaction(
                reference, root.GetProperty("email").GetString()!, long.Parse(root.GetProperty("amount").GetString()!),
                root.GetProperty("currency").GetString()!, "abandoned");
            return Json(HttpStatusCode.OK, new
            {
                status = true,
                data = new { authorization_url = $"https://checkout.paystack.test/{reference}", access_code = $"ac_{reference}", reference }
            });
        }

        if (request.Method == HttpMethod.Get && path.StartsWith("/transaction/verify/", StringComparison.Ordinal))
        {
            Interlocked.Increment(ref VerifyCalls);
            var reference = Uri.UnescapeDataString(path["/transaction/verify/".Length..]);
            if (!_transactions.TryGetValue(reference, out var t)) return Json(HttpStatusCode.BadRequest, new { status = false, message = "Transaction reference not found" });
            return Json(HttpStatusCode.OK, new
            {
                status = true,
                data = new
                {
                    id = 4099260516L,
                    status = t.Status,
                    reference = t.Reference,
                    amount = t.AmountMinor,
                    currency = t.Currency,
                    paid_at = t.Status == "success" ? "2026-12-05T10:00:00.000Z" : null
                }
            });
        }

        return Json(HttpStatusCode.NotFound, new { status = false });
    }

    private static HttpResponseMessage Json(HttpStatusCode status, object body) =>
        new(status) { Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json") };
}

/// <summary>A fresh handler per HttpClient handler rotation, all sharing one <see cref="FakePaystack"/>.</summary>
public sealed class FakePaystackHandler(FakePaystack paystack) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        return paystack.Handle(request, body);
    }
}
