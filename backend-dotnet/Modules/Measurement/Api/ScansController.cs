using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Api;

/// <summary>
/// Body scans. Only customers can start one (T41c). Reading and erasing stay open to every role, so anyone who scanned
/// before that rule can still see and delete their own data.
/// </summary>
[ApiController]
[Route("api/scans")]
public sealed class ScansController(
    CreateScan createScan,
    DispatchScan dispatchScan,
    CompleteScan completeScan,
    GetScan getScan,
    ListMyScans listMyScans,
    DeleteMyScanData deleteMyScanData,
    GetMyScanQuota getMyQuota) : ControllerBase
{
    [Authorize(Roles = "Customer")]
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateScanRequest request, CancellationToken ct)
    {
        var result = await createScan.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/scans/{result.Value!.ScanId}", result.Value)
            : result.Error!.ToActionResult();
    }

    [Authorize(Roles = "Customer")]
    [HttpPost("{scanId}/dispatch")]
    public async Task<IActionResult> Dispatch(string scanId, CancellationToken ct)
    {
        var result = await dispatchScan.HandleAsync(User.UserId()!, scanId, ct);
        return result.IsSuccess ? Accepted(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Worker callback. Anonymous by design: authenticated by HMAC signature inside the use case.</summary>
    [AllowAnonymous]
    [HttpPost("{scanId}/complete")]
    public async Task<IActionResult> Complete(string scanId, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawBody = await reader.ReadToEndAsync(ct);

        var result = await completeScan.HandleAsync(
            scanId,
            rawBody,
            Request.Headers["X-TailorFit-Timestamp"].FirstOrDefault(),
            Request.Headers["X-TailorFit-Signature"].FirstOrDefault(),
            ct);

        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Declared before <c>{scanId}</c> so the literal "me" always routes here.</summary>
    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> ListMine(CancellationToken ct)
    {
        var scans = await listMyScans.HandleAsync(User.UserId()!, ct);
        return Ok(scans);
    }

    [Authorize]
    [HttpGet("me/quota")]
    public async Task<IActionResult> MyQuota(CancellationToken ct) => Ok(await getMyQuota.HandleAsync(User.UserId()!, ct));

    [Authorize]
    [HttpDelete("me")]
    public async Task<IActionResult> DeleteMine(CancellationToken ct)
    {
        var result = await deleteMyScanData.HandleAsync(User.UserId()!, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [Authorize]
    [HttpGet("{scanId}")]
    public async Task<IActionResult> GetById(string scanId, CancellationToken ct)
    {
        var result = await getScan.HandleAsync(User.UserId()!, scanId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
