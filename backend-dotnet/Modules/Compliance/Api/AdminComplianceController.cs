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
    LiftBlacklistEntry liftBlacklist) : ControllerBase
{
    [HttpGet("users/{userId}")]
    public async Task<IActionResult> GetUser(string userId, CancellationToken ct)
    {
        var result = await getUser.HandleAsync(userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("guarantors")]
    public async Task<IActionResult> Guarantors(
        [FromQuery] string? status, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listGuarantors.HandleAsync(status, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("guarantors/{guarantorId}/verify")]
    public async Task<IActionResult> Verify(string guarantorId, [FromBody] VerifyGuarantorRequest request, CancellationToken ct)
    {
        var result = await verifyGuarantor.HandleAsync(User.UserId()!, guarantorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("guarantors/{guarantorId}/reject")]
    public async Task<IActionResult> Reject(string guarantorId, [FromBody] RejectGuarantorRequest request, CancellationToken ct)
    {
        var result = await rejectGuarantor.HandleAsync(User.UserId()!, guarantorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("blacklist")]
    public async Task<IActionResult> Blacklist(
        [FromQuery] string? kind, [FromQuery] string? search, [FromQuery] bool? includeRemoved,
        [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await listBlacklist.HandleAsync(kind, search, includeRemoved ?? false, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("blacklist")]
    public async Task<IActionResult> AddToBlacklist([FromBody] CreateBlacklistEntryRequest request, CancellationToken ct)
    {
        var result = await addBlacklist.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/admin/compliance/blacklist", result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("blacklist/{entryId}/remove")]
    public async Task<IActionResult> RemoveFromBlacklist(string entryId, [FromBody] RemoveBlacklistEntryRequest request, CancellationToken ct)
    {
        var result = await liftBlacklist.HandleAsync(User.UserId()!, entryId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
