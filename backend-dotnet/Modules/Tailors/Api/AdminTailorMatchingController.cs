using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Tailors.Application;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Tailors.Api;

/// <summary>Admin controls for custom-order tailor matching weights and search radii (T30).</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin/tailor-matching/settings")]
public sealed class AdminTailorMatchingController(
    GetTailorMatchingSettings getSettings,
    SaveTailorMatchingSettings saveSettings) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) =>
        Ok(await getSettings.HandleAsync(ct));

    [HttpPut]
    public async Task<IActionResult> Save([FromBody] SaveTailorMatchingSettingsRequest request, CancellationToken ct)
    {
        var result = await saveSettings.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
