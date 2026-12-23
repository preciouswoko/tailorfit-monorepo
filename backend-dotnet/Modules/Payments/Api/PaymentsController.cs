using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Infrastructure;

namespace TailorFit.Modules.Payments.Api;

/// <summary>Customers pay for accepted orders and check the result. Caller and role come from the JWT.</summary>
[ApiController]
[Authorize]
public sealed class PaymentsController(StartOrderPayment start, GetPayment getPayment) : ControllerBase
{
    [HttpPost("api/orders/{orderId}/payments")]
    [EnableRateLimiting(RateLimits.Payments)]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> Start(string orderId, CancellationToken ct)
    {
        var result = await start.HandleAsync(User.UserId()!, orderId, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("api/payments/{reference}")]
    [EnableRateLimiting(RateLimits.PaymentStatus)]
    [Authorize(Policy = AdminPolicies.FinanceWhenAdmin)]
    public async Task<IActionResult> Get(string reference, CancellationToken ct)
    {
        var result = await getPayment.HandleAsync(User.UserId()!, User.RoleOrDefault(), reference, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>
/// Paystack's webhook. No JWT: the HMAC-SHA512 signature over the raw body, with the secret key, is the proof, and
/// the payment is then confirmed with Paystack's verify API before any money is recorded.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/payments/paystack/webhook")]
public sealed class PaystackWebhookController(HandlePaymentWebhook webhook) : ControllerBase
{
    public const int MaxBodyBytes = 64 * 1024;

    [HttpPost]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);

        var result = await webhook.HandleAsync(buffer.ToArray(), Request.Headers[PaystackProvider.SignatureHeader].FirstOrDefault(), ct);
        return result.IsSuccess ? Ok() : result.Error!.ToActionResult();
    }
}

/// <summary>Operations: one order's money and the reconciliation report.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin/payments")]
public sealed class AdminPaymentsController(GetOrderMoney orderMoney, ReconcilePayments reconcile) : ControllerBase
{
    [HttpGet("orders/{orderId}")]
    public async Task<IActionResult> Order(string orderId, CancellationToken ct)
    {
        var result = await orderMoney.HandleAsync(orderId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("reconciliation")]
    public async Task<IActionResult> Reconciliation(CancellationToken ct) => Ok(await reconcile.HandleAsync(ct));
}
