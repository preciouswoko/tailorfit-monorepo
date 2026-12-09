using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace TailorFit.Api.Tests.Integration.Infrastructure;

/// <summary>
/// Stands in for api.paystack.co: /transaction/initialize records the reference, /transaction/verify reports what a
/// test set with <see cref="Complete"/>. Webhooks are signed with <see cref="SecretKey"/> exactly as Paystack signs them.
/// Payouts: /bank lists <see cref="Banks"/>, /bank/resolve knows every 10-digit number except <see cref="UnknownAccount"/>,
/// /transfer records each transfer (status <see cref="NextTransferStatus"/>, deduplicated by reference), and /refund
/// records refunds as pending until <see cref="SetRefundStatus"/>.
/// </summary>
public sealed class FakePaystack
{
    public const string SecretKey = "sk_test_integration_secret";

    private readonly ConcurrentDictionary<string, Transaction> _transactions = new();

    public int VerifyCalls;

    public const string UnknownAccount = "0000000000";
    public static readonly (string Code, string Name)[] Banks = [("058", "Guaranty Trust Bank"), ("044", "Access Bank")];

    private readonly ConcurrentDictionary<string, Transfer> _transfers = new();
    private readonly ConcurrentDictionary<string, RefundRecord> _refunds = new();
    private int _refundIds = 1000;

    /// <summary>What Paystack says when the next transfer is sent: success, pending, failed, or "refuse" for an HTTP 400.</summary>
    public string NextTransferStatus { get; set; } = "success";

    public sealed record Transfer(string Reference, string Recipient, long AmountMinor, string Status, string TransferCode);

    public sealed record RefundRecord(string Id, string TransactionReference, long AmountMinor, string Status);

    public IReadOnlyList<Transfer> TransfersTo(string recipient) => _transfers.Values.Where(t => t.Recipient == recipient).ToList();

    public IReadOnlyList<RefundRecord> RefundsFor(string transactionReference) =>
        _refunds.Values.Where(r => r.TransactionReference == transactionReference).OrderBy(r => r.Id).ToList();

    public void SetTransferStatus(string reference, string status) => _transfers[reference] = _transfers[reference] with { Status = status };

    public void SetRefundStatus(string id, string status) => _refunds[id] = _refunds[id] with { Status = status };

    /// <summary>The recipient code the fake gives an account number.</summary>
    public static string RecipientFor(string accountNumber) => $"RCP_{accountNumber}";

    public static byte[] Event(string type, object data) => JsonSerializer.SerializeToUtf8Bytes(new { @event = type, data });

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

        return HandlePayouts(request, path, body) ?? Json(HttpStatusCode.NotFound, new { status = false });
    }

    private HttpResponseMessage? HandlePayouts(HttpRequestMessage request, string path, string? body)
    {
        var query = System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query);
        if (request.Method == HttpMethod.Get && path == "/bank")
            return Json(HttpStatusCode.OK, new { status = true, data = Banks.Select(b => new { name = b.Name, code = b.Code, active = true }) });

        if (request.Method == HttpMethod.Get && path == "/bank/resolve")
        {
            var number = query["account_number"];
            return number == UnknownAccount || Banks.All(b => b.Code != query["bank_code"])
                ? Json(HttpStatusCode.UnprocessableEntity, new { status = false, message = "Could not resolve account name." })
                : Json(HttpStatusCode.OK, new { status = true, data = new { account_number = number, account_name = "ADA OBI" } });
        }

        if (request.Method == HttpMethod.Post && path == "/transferrecipient")
        {
            using var json = JsonDocument.Parse(body!);
            var number = json.RootElement.GetProperty("account_number").GetString()!;
            return Json(HttpStatusCode.Created, new { status = true, data = new { recipient_code = RecipientFor(number) } });
        }

        if (request.Method == HttpMethod.Post && path == "/transfer")
        {
            using var json = JsonDocument.Parse(body!);
            var root = json.RootElement;
            var reference = root.GetProperty("reference").GetString()!;
            if (NextTransferStatus == "refuse") return Json(HttpStatusCode.BadRequest, new { status = false, message = "Your balance is not enough to fulfil this request" });
            var transfer = _transfers.GetOrAdd(reference, r => new Transfer(
                r, root.GetProperty("recipient").GetString()!, root.GetProperty("amount").GetInt64(), NextTransferStatus, $"TRF_{r[^8..]}"));
            return Json(HttpStatusCode.OK, new { status = true, data = TransferData(transfer) });
        }

        if (request.Method == HttpMethod.Get && path.StartsWith("/transfer/verify/", StringComparison.Ordinal))
        {
            var reference = Uri.UnescapeDataString(path["/transfer/verify/".Length..]);
            return _transfers.TryGetValue(reference, out var t)
                ? Json(HttpStatusCode.OK, new { status = true, data = TransferData(t) })
                : Json(HttpStatusCode.NotFound, new { status = false, message = "Transfer not found" });
        }

        if (request.Method == HttpMethod.Post && path == "/refund")
        {
            using var json = JsonDocument.Parse(body!);
            var root = json.RootElement;
            var reference = root.GetProperty("transaction").GetString()!;
            var amount = root.GetProperty("amount").GetInt64();
            if (!_transactions.TryGetValue(reference, out var paid) || paid.Status != "success")
                return Json(HttpStatusCode.BadRequest, new { status = false, message = "Transaction not found" });
            var refunded = _refunds.Values.Where(r => r.TransactionReference == reference && r.Status != "failed").Sum(r => r.AmountMinor);
            if (amount > paid.AmountMinor - refunded)
                return Json(HttpStatusCode.BadRequest, new { status = false, message = "Refund amount cannot be more than the transaction amount" });
            var id = Interlocked.Increment(ref _refundIds).ToString();
            var record = _refunds[id] = new RefundRecord(id, reference, amount, "pending");
            return Json(HttpStatusCode.OK, new { status = true, data = new { id = long.Parse(record.Id), status = record.Status, amount } });
        }

        if (request.Method == HttpMethod.Get && path.StartsWith("/refund/", StringComparison.Ordinal))
        {
            return _refunds.TryGetValue(path["/refund/".Length..], out var r)
                ? Json(HttpStatusCode.OK, new { status = true, data = new { id = long.Parse(r.Id), status = r.Status, amount = r.AmountMinor } })
                : Json(HttpStatusCode.NotFound, new { status = false });
        }

        return null;
    }

    private static object TransferData(Transfer t) =>
        new { reference = t.Reference, status = t.Status, amount = t.AmountMinor, transfer_code = t.TransferCode, currency = "NGN" };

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
