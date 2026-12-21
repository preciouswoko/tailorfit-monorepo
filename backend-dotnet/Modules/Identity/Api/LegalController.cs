using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>Legal documents and the caller's acceptance of them. The terms gate never blocks this path.</summary>
[ApiController]
[Authorize]
[Route("api/legal")]
public sealed class LegalController(
    GetCurrentLegalDocuments getCurrent,
    GetMyTermsStatus getStatus,
    AcceptTerms acceptTerms) : ControllerBase
{
    /// <summary>Public so the app can show the terms before sign-up. Read-only and holds no personal data.</summary>
    [AllowAnonymous]
    [HttpGet("documents/current")]
    public async Task<IActionResult> Current([FromQuery] string? role, CancellationToken ct)
    {
        var result = await getCurrent.HandleAsync(role, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("me")]
    public async Task<IActionResult> Me(CancellationToken ct) =>
        Ok(await getStatus.HandleAsync(User.UserId()!, User.RoleOrDefault(), ct));

    [HttpPost("me/accept")]
    public async Task<IActionResult> Accept([FromBody] AcceptTermsRequest request, CancellationToken ct)
    {
        var result = await acceptTerms.HandleAsync(User.UserId()!, User.RoleOrDefault(), request, HttpContext.ClientOrigin(), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>Publish new versions and see who accepted them. Admin only.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Compliance)]
[Route("api/admin/legal/documents")]
public sealed class AdminLegalController(
    ListLegalDocuments list,
    PublishLegalDocument publish,
    ListTermsAcceptances acceptances) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string? kind, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(kind, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost]
    public async Task<IActionResult> Publish([FromBody] PublishLegalDocumentRequest request, CancellationToken ct)
    {
        var result = await publish.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/admin/legal/documents?kind={result.Value!.Kind}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpGet("{documentId}/acceptances")]
    public async Task<IActionResult> Acceptances(string documentId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await acceptances.HandleAsync(documentId, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
