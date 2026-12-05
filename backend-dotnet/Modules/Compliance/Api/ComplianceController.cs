using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Compliance.Application;
using TailorFit.Modules.Compliance.Contracts;

namespace TailorFit.Modules.Compliance.Api;

/// <summary>The caller's own due diligence: next of kin and guarantors. The user id always comes from the JWT.</summary>
[ApiController]
[Authorize]
[Route("api/compliance/me")]
public sealed class ComplianceController(
    GetMyDueDiligence getStatus,
    SaveNextOfKin saveNextOfKin,
    AddGuarantor addGuarantor,
    ChangeGuarantor changeGuarantor,
    RemoveGuarantor removeGuarantor) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var result = await getStatus.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("next-of-kin")]
    public async Task<IActionResult> SaveNextOfKin([FromBody] NextOfKinRequest request, CancellationToken ct)
    {
        var result = await saveNextOfKin.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("guarantors")]
    public async Task<IActionResult> AddGuarantor([FromBody] GuarantorRequest request, CancellationToken ct)
    {
        var result = await addGuarantor.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/compliance/me", result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("guarantors/{guarantorId}")]
    public async Task<IActionResult> ChangeGuarantor(string guarantorId, [FromBody] GuarantorRequest request, CancellationToken ct)
    {
        var result = await changeGuarantor.HandleAsync(User.UserId()!, guarantorId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("guarantors/{guarantorId}")]
    public async Task<IActionResult> RemoveGuarantor(string guarantorId, CancellationToken ct)
    {
        var result = await removeGuarantor.HandleAsync(User.UserId()!, guarantorId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
