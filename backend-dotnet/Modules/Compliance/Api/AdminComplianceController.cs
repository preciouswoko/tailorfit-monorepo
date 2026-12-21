using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Application;
using TailorFit.Modules.Compliance.Contracts;

namespace TailorFit.Modules.Compliance.Api;

/// <summary>Admin due diligence: a user's status, the guarantor investigation queue and the blacklist.</summary>
[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/admin/compliance")]
public sealed class AdminComplianceController(
    GetUserDueDiligence getUser,
    ListGuarantorsForReview listGuarantors,
    VerifyGuarantor verifyGuarantor,
    RejectGuarantor rejectGuarantor,
    ListBlacklistEntries listBlacklist,
    AddBlacklistEntry addBlacklist,
    LiftBlacklistEntry liftBlacklist,
    ListCustomerKycForReview listCustomerKyc,
    GetCustomerKycForReview getCustomerKyc,
    VerifyCustomerKyc verifyCustomerKyc,
    RejectCustomerKyc rejectCustomerKyc,
    ListKycConfirmations listConfirmations,
    RequestKycConfirmationUpload requestConfirmationUpload,
    DeleteKycConfirmation deleteConfirmation) : ControllerBase
{
    [HttpGet("users/{userId}")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> GetUser(string userId, CancellationToken ct)
    {
        var result = await getUser.HandleAsync(userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("guarantors")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> Guarantors(
        [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listGuarantors.HandleAsync(status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("guarantors/{guarantorId}/verify")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> Verify(string guarantorId, [FromBody] VerifyGuarantorRequest request, CancellationToken ct)
    {
        var result = await verifyGuarantor.HandleAsync(User.UserId()!, guarantorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("guarantors/{guarantorId}/reject")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> Reject(string guarantorId, [FromBody] RejectGuarantorRequest request, CancellationToken ct)
    {
        var result = await rejectGuarantor.HandleAsync(User.UserId()!, guarantorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("blacklist")]
    [Authorize(Policy = AdminPolicies.Compliance)]
    public async Task<IActionResult> Blacklist(
        [FromQuery] string? kind, [FromQuery] string? search, [FromQuery] bool? includeRemoved,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listBlacklist.HandleAsync(kind, search, includeRemoved ?? false, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("blacklist")]
    [Authorize(Policy = AdminPolicies.Compliance)]
    public async Task<IActionResult> AddToBlacklist([FromBody] CreateBlacklistEntryRequest request, CancellationToken ct)
    {
        var result = await addBlacklist.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/admin/compliance/blacklist", result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("blacklist/{entryId}/remove")]
    [Authorize(Policy = AdminPolicies.Compliance)]
    public async Task<IActionResult> RemoveFromBlacklist(string entryId, [FromBody] RemoveBlacklistEntryRequest request, CancellationToken ct)
    {
        var result = await liftBlacklist.HandleAsync(User.UserId()!, entryId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("customer-kyc")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> CustomerKycQueue(
        [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listCustomerKyc.HandleAsync(status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("customer-kyc/{kycId}")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> GetCustomerKyc(string kycId, CancellationToken ct)
    {
        var result = await getCustomerKyc.HandleAsync(kycId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("customer-kyc/{kycId}/verify")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> VerifyCustomerKyc(string kycId, [FromBody] VerifyCustomerKycRequest? request, CancellationToken ct)
    {
        var result = await verifyCustomerKyc.HandleAsync(User.UserId()!, kycId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("customer-kyc/{kycId}/reject")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> RejectCustomerKyc(string kycId, [FromBody] RejectCustomerKycRequest request, CancellationToken ct)
    {
        var result = await rejectCustomerKyc.HandleAsync(User.UserId()!, kycId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("kyc-confirmations")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> ListKycConfirmations(
        [FromQuery] string? subjectType, [FromQuery] string? subjectId, CancellationToken ct)
    {
        var result = await listConfirmations.HandleAsync(subjectType, subjectId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("kyc-confirmations")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> RequestKycConfirmationUpload(
        [FromBody] RequestKycConfirmationUploadRequest request, CancellationToken ct)
    {
        var result = await requestConfirmationUpload.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/admin/compliance/kyc-confirmations", result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("kyc-confirmations/{attachmentId}")]
    [Authorize(Policy = AdminPolicies.UsersKyc)]
    public async Task<IActionResult> DeleteKycConfirmation(string attachmentId, CancellationToken ct)
    {
        var result = await deleteConfirmation.HandleAsync(User.UserId()!, attachmentId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
