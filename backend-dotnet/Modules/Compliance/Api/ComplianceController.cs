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
    RemoveGuarantor removeGuarantor,
    GetMyCustomerKyc getMyKyc,
    SaveMyCustomerKyc saveMyKyc,
    UploadMyCustomerKycDocument uploadMyKycDocument,
    DeleteMyCustomerKycDocument deleteMyKycDocument,
    SubmitMyCustomerKyc submitMyKyc) : ControllerBase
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

    [HttpGet("kyc")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> GetMyKyc(CancellationToken ct)
    {
        var result = await getMyKyc.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPut("kyc")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> SaveMyKyc([FromBody] SaveCustomerKycRequest request, CancellationToken ct)
    {
        var result = await saveMyKyc.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("kyc/documents")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> UploadMyKycDocument([FromBody] CustomerKycDocumentUploadRequest request, CancellationToken ct)
    {
        var result = await uploadMyKycDocument.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/compliance/me/kyc", result.Value) : result.Error!.ToActionResult();
    }

    [HttpDelete("kyc/documents/{documentId}")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> DeleteMyKycDocument(string documentId, CancellationToken ct)
    {
        var result = await deleteMyKycDocument.HandleAsync(User.UserId()!, documentId, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }

    [HttpPost("kyc/submit")]
    [Authorize(Roles = "Customer")]
    public async Task<IActionResult> SubmitMyKyc(CancellationToken ct)
    {
        var result = await submitMyKyc.HandleAsync(User.UserId()!, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
