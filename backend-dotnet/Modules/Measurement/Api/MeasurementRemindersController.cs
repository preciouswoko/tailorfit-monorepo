using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Measurement.Application;
using TailorFit.Modules.Measurement.Contracts;

namespace TailorFit.Modules.Measurement.Api;

/// <summary>The signed-in customer's retake reminder.</summary>
[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/measurements/reminder")]
public sealed class MeasurementRemindersController(GetMyMeasurementReminder get, SetMyMeasurementReminder set) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await get.HandleAsync(User.UserId()!, ct));

    [HttpPut]
    public async Task<IActionResult> Set([FromBody] SetMeasurementReminderRequest request, CancellationToken ct)
    {
        var result = await set.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}

/// <summary>Admin settings for retake reminders: on or off for everyone, and the interval.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Support)]
[Route("api/admin/measurements/reminder-settings")]
public sealed class AdminMeasurementReminderSettingsController(
    GetMeasurementReminderSettings get,
    SetMeasurementReminderSettings set) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct) => Ok(await get.HandleAsync(ct));

    [HttpPut]
    public async Task<IActionResult> Set([FromBody] SetMeasurementReminderSettingsRequest request, CancellationToken ct)
    {
        var result = await set.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
