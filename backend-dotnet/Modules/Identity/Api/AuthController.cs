using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>
/// Sign-up, sign-in and session endpoints. Register, login, refresh and the two password-reset endpoints are
/// anonymous by design: each is authenticated by what it carries (password, refresh token or reset token).
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    RegisterUser registerUser,
    LoginUser loginUser,
    RefreshSession refreshSession,
    Logout logout,
    RequestPasswordReset requestPasswordReset,
    ResetPassword resetPassword) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct)
    {
        var result = await registerUser.HandleAsync(request, HttpContext.Origin(), ct);
        return result.IsSuccess
            ? Created("/api/users/me", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPost("login")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await loginUser.HandleAsync(request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh([FromBody] RefreshSessionRequest request, CancellationToken ct)
    {
        var result = await refreshSession.HandleAsync(request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromBody] LogoutRequest request, CancellationToken ct)
    {
        await logout.HandleAsync(User.UserId()!, request, ct);
        return NoContent();
    }

    /// <summary>Always 202, whether or not the email has an account, so accounts can't be discovered.</summary>
    [HttpPost("password-reset/request")]
    public async Task<IActionResult> RequestReset([FromBody] PasswordResetRequest request, CancellationToken ct)
    {
        await requestPasswordReset.HandleAsync(request, ct);
        return Accepted();
    }

    [HttpPost("password-reset/confirm")]
    public async Task<IActionResult> ConfirmReset([FromBody] PasswordResetConfirmRequest request, CancellationToken ct)
    {
        var result = await resetPassword.HandleAsync(request, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
