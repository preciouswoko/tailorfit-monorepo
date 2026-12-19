using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.DesignIdeas.Application;
using TailorFit.Modules.DesignIdeas.Contracts;

namespace TailorFit.Modules.DesignIdeas.Api;

/// <summary>Fabric photo to design ideas (T38), for customers; plus the worker's signed callback.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/design-ideas")]
public sealed class DesignIdeasController(
    StartDesignIdea start,
    SubmitDesignIdea submit,
    GetDesignIdea get,
    ChooseDesignOption choose,
    CompleteDesignIdeaJob complete) : ControllerBase
{
    [HttpGet("questions")]
    public IActionResult Questions() => Ok(DesignIdeaMapper.Questionnaire);

    [HttpPost]
    public async Task<IActionResult> Start([FromBody] StartDesignIdeaRequest request, CancellationToken ct)
    {
        var result = await start.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("{ideaId}")]
    public async Task<IActionResult> Get(string ideaId, CancellationToken ct)
    {
        var result = await get.HandleAsync(User.UserId()!, ideaId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{ideaId}/submit")]
    public async Task<IActionResult> Submit(string ideaId, [FromBody] SubmitDesignIdeaRequest request, CancellationToken ct)
    {
        var result = await submit.HandleAsync(User.UserId()!, ideaId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{ideaId}/choose")]
    public async Task<IActionResult> Choose(string ideaId, [FromBody] ChooseDesignOptionRequest request, CancellationToken ct)
    {
        var result = await choose.HandleAsync(User.UserId()!, ideaId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Worker callback. Anonymous by design: authenticated by HMAC signature inside the use case (fails closed).</summary>
    [AllowAnonymous]
    [HttpPost("{ideaId}/complete")]
    public async Task<IActionResult> Complete(string ideaId, CancellationToken ct)
    {
        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawBody = await reader.ReadToEndAsync(ct);
        var result = await complete.HandleAsync(
            ideaId,
            rawBody,
            Request.Headers["X-TailorFit-Timestamp"].FirstOrDefault(),
            Request.Headers["X-TailorFit-Signature"].FirstOrDefault(),
            ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
