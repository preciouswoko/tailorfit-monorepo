using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;

namespace TailorFit.Modules.Payments.Api;

/// <summary>Tailors and riders: the bank account they are paid to, and their payouts. Caller and role come from the JWT.</summary>
[ApiController]
[Authorize(Roles = "Tailor,Rider")]
[Route("api/payouts")]
public sealed class PayoutsController(
    ListPayoutBanks banks, GetMyPayoutAccount getAccount, SetMyPayoutAccount setAccount, ListMyPayouts listMine,
    ListMyFabricInvoices listMyInvoices, GetTailorDebt getDebt) : ControllerBase
{
    [HttpGet("banks")]
    public async Task<IActionResult> Banks(CancellationToken ct)
    {
        var result = await banks.HandleAsync(ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("account")]
    public async Task<IActionResult> Account(CancellationToken ct)
    {
        var result = await getAccount.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("account")]
    [EnableRateLimiting(RateLimits.Payments)]
    public async Task<IActionResult> SetAccount([FromBody] SetPayoutAccountRequest request, CancellationToken ct)
    {
        var result = await setAccount.HandleAsync(User.UserId()!, User.RoleOrDefault(), request, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("me")]
    public async Task<IActionResult> Mine([FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listMine.HandleAsync(User.UserId()!, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>What the caller owes TailorFit (T29): late orders and rider trips they were responsible for. Riders owe nothing here.</summary>
    [HttpGet("me/owed")]
    public async Task<IActionResult> MyDebt(CancellationToken ct) => Ok(await getDebt.HandleAsync(User.UserId()!, ct));

    /// <summary>Invoices for fabric damaged or lost through the caller's fault, and what is still owed.</summary>
    [HttpGet("fabric-invoices")]
    public async Task<IActionResult> MyFabricInvoices(
        [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listMyInvoices.HandleAsync(User.UserId()!, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>Operations: the payout queue, hold and resume, the freeze switch, and refunds. Every change is audit-logged.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin")]
public sealed class AdminPayoutsController(
    ListPayouts list, ChangePayoutHold hold, GetPayoutFreeze getFreeze, SetPayoutFreeze setFreeze, GetTailorAdvance getAdvance,
    SetTailorAdvance setAdvance, RequestRefund refund, RetryRefund retryRefund, GetTailorDebt getDebt, WaiveTailorDebt waiveDebt,
    ListTailorDebtors listDebtors, RecordTailorDebtPayment recordDebtPayment)
    : ControllerBase
{
    /// <summary>What a tailor owes TailorFit (T29), by their user id.</summary>
    [HttpGet("tailor-debts/{tailorUserId}")]
    public async Task<IActionResult> TailorDebt(string tailorUserId, CancellationToken ct) =>
        Ok(await getDebt.HandleAsync(tailorUserId, ct));

    /// <summary>Every tailor who owes TailorFit money, largest debt first.</summary>
    [HttpGet("tailor-debts")]
    public async Task<IActionResult> TailorDebtors(CancellationToken ct) => Ok(await listDebtors.HandleAsync(ct));

    /// <summary>Records a bank transfer the tailor made towards what they owe. Audit-logged.</summary>
    [HttpPost("tailor-debts/{tailorUserId}/payments")]
    public async Task<IActionResult> RecordTailorDebtPayment(
        string tailorUserId, [FromBody] RecordTailorDebtPaymentRequest request, CancellationToken ct)
    {
        var result = await recordDebtPayment.HandleAsync(User.UserId()!, tailorUserId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Writes off part or all of what a tailor owes, with a reason (T29). Audit-logged.</summary>
    [HttpPost("tailor-debts/{tailorUserId}/waive")]
    public async Task<IActionResult> WaiveTailorDebt(string tailorUserId, [FromBody] WaiveTailorDebtRequest request, CancellationToken ct)
    {
        var result = await waiveDebt.HandleAsync(User.UserId()!, tailorUserId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("payouts")]
    public async Task<IActionResult> List(
        [FromQuery] string? status, [FromQuery] string? userId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(userId, status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("payouts/{payoutId}/hold")]
    public async Task<IActionResult> Hold(string payoutId, [FromBody] PayoutActionRequest request, CancellationToken ct)
    {
        var result = await hold.HoldAsync(User.UserId()!, payoutId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("payouts/{payoutId}/resume")]
    public async Task<IActionResult> Resume(string payoutId, [FromBody] PayoutActionRequest request, CancellationToken ct)
    {
        var result = await hold.ResumeAsync(User.UserId()!, payoutId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("payouts/freeze")]
    public async Task<IActionResult> Freeze(CancellationToken ct) => Ok(await getFreeze.HandleAsync(ct));

    [HttpPut("payouts/freeze")]
    public async Task<IActionResult> SetFreeze([FromBody] SetPayoutFreezeRequest request, CancellationToken ct)
    {
        var result = await setFreeze.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("payouts/tailor-advance")]
    public async Task<IActionResult> TailorAdvance(CancellationToken ct) => Ok(await getAdvance.HandleAsync(ct));

    [HttpPut("payouts/tailor-advance")]
    public async Task<IActionResult> SetTailorAdvance([FromBody] SetTailorAdvanceRequest request, CancellationToken ct)
    {
        var result = await setAdvance.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("payments/orders/{orderId}/refunds")]
    public async Task<IActionResult> Refund(string orderId, [FromBody] CreateRefundRequest request, CancellationToken ct)
    {
        var result = await refund.HandleAsync(User.UserId()!, orderId, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("refunds/{refundId}/retry")]
    public async Task<IActionResult> RetryRefund(string refundId, [FromBody] PayoutActionRequest request, CancellationToken ct)
    {
        var result = await retryRefund.HandleAsync(User.UserId()!, refundId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
