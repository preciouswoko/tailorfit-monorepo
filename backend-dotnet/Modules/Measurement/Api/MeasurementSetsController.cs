using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Api;

/// <summary>The caller's own measurement sets. Every route is scoped to the signed-in owner.</summary>
[ApiController]
[Authorize]
[Route("api/measurements/sets")]
public sealed class MeasurementSetsController(
    ListMyMeasurementSets list,
    CreateMeasurementSet create,
    GetMyMeasurementSet get,
    UpdateMeasurementSet update,
    AddMyMeasurementVersion addVersion,
    GetMyMeasurementVersion getVersion) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct) => Ok(await list.HandleAsync(User.UserId()!, ct));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateMeasurementSetRequest request, CancellationToken ct)
    {
        var result = await create.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/measurements/sets/{result.Value!.SetId}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpGet("{setId}")]
    public async Task<IActionResult> Get(string setId, CancellationToken ct)
    {
        var result = await get.HandleAsync(User.UserId()!, setId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPatch("{setId}")]
    public async Task<IActionResult> Update(string setId, [FromBody] UpdateMeasurementSetRequest request, CancellationToken ct)
    {
        var result = await update.HandleAsync(User.UserId()!, setId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{setId}/versions")]
    public async Task<IActionResult> AddVersion(string setId, [FromBody] AddMeasurementVersionRequest request, CancellationToken ct)
    {
        var result = await addVersion.HandleAsync(User.UserId()!, setId, request, ct);
        return result.IsSuccess
            ? Created($"/api/measurements/sets/{setId}/versions/{result.Value!.Number}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpGet("{setId}/versions/{number:int}")]
    public async Task<IActionResult> GetVersion(string setId, int number, CancellationToken ct)
    {
        var result = await getVersion.HandleAsync(User.UserId()!, setId, number, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
