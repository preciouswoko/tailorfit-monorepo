using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>Admin team management: create staff accounts, assign RBAC permissions, suspend/reactivate and reset passwords.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.SuperAdmin)]
[Route("api/admin/staff")]
public sealed class AdminStaffController(
    ListAdminStaff listStaff,
    CreateAdminStaff createStaff,
    UpdateAdminStaff updateStaff,
    SetAdminStaffSuspension suspension,
    ResetAdminStaffPassword resetPassword) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> List(CancellationToken ct)
    {
        var result = await listStaff.HandleAsync(ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateAdminStaffRequest request, CancellationToken ct)
    {
        var result = await createStaff.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/admin/staff/{result.Value!.UserId}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPatch("{userId}")]
    public async Task<IActionResult> Update(string userId, [FromBody] UpdateAdminStaffRequest request, CancellationToken ct)
    {
        var result = await updateStaff.HandleAsync(User.UserId()!, userId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{userId}/suspend")]
    public async Task<IActionResult> Suspend(string userId, CancellationToken ct)
    {
        var result = await suspension.SuspendAsync(User.UserId()!, userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{userId}/reactivate")]
    public async Task<IActionResult> Reactivate(string userId, CancellationToken ct)
    {
        var result = await suspension.ReactivateAsync(User.UserId()!, userId, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("{userId}/reset-password")]
    public async Task<IActionResult> ResetPassword(
        string userId,
        [FromBody] ResetAdminStaffPasswordRequest request,
        CancellationToken ct)
    {
        var result = await resetPassword.HandleAsync(User.UserId()!, userId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
