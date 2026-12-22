using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

/// <summary>
/// Sign-up, sign-in and session endpoints. Register, login, login/verify, refresh and the two password-reset endpoints
/// are anonymous by design: each is authenticated by what it carries (password, emailed code, refresh token or reset token).
/// </summary>
[ApiController]
[Route("api/auth")]
public sealed class AuthController(
    RegisterUser registerUser,
    LoginUser loginUser,
    VerifyLogin verifyLogin,
    RefreshSession refreshSession,
    Logout logout,
    RequestPasswordReset requestPasswordReset,
    ResetPassword resetPassword) : ControllerBase
{
    [HttpPost("register")]
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct)
    {
        HttpContext.Items["tf_auth_attempt_email"] = request.Email?.Trim();
        var result = await registerUser.HandleAsync(request, HttpContext.ClientOrigin(), ct);
        if (!result.IsSuccess) HttpContext.Items["tf_error_message"] = result.Error?.Message;
        return result.IsSuccess
            ? Created("/api/users/me", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPost("login")]
    [EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        HttpContext.Items["tf_auth_attempt_email"] = !string.IsNullOrWhiteSpace(request.Email)
            ? request.Email.Trim()
            : request.PhoneNumber?.Trim();
        var result = await loginUser.HandleAsync(request, HttpContext.ClientOrigin(), ct);
        if (!result.IsSuccess) HttpContext.Items["tf_error_message"] = result.Error?.Message;
        if (result.IsSuccess && result.Value!.Challenge is { } challenge)
            return Accepted(challenge);
        return result.IsSuccess ? Ok(result.Value!.Session) : result.Error!.ToActionResult();
    }

    [HttpPost("login/verify")]
    [EnableRateLimiting(RateLimits.Login)]
    public async Task<IActionResult> VerifyLogin([FromBody] VerifyLoginRequest request, CancellationToken ct)
    {
        var result = await verifyLogin.HandleAsync(request, HttpContext.ClientOrigin(), ct);
        if (!result.IsSuccess) HttpContext.Items["tf_error_message"] = result.Error?.Message;
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("refresh")]
    [EnableRateLimiting(RateLimits.Session)]
    public async Task<IActionResult> Refresh([FromBody] RefreshSessionRequest request, CancellationToken ct)
    {
        var result = await refreshSession.HandleAsync(request, HttpContext.ClientOrigin(), ct);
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
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> RequestReset([FromBody] PasswordResetRequest request, CancellationToken ct)
    {
        await requestPasswordReset.HandleAsync(request, ct);
        return Accepted();
    }

    [HttpPost("password-reset/confirm")]
    [EnableRateLimiting(RateLimits.Account)]
    public async Task<IActionResult> ConfirmReset([FromBody] PasswordResetConfirmRequest request, CancellationToken ct)
    {
        var result = await resetPassword.HandleAsync(request, ct);
        return result.IsSuccess ? NoContent() : result.Error!.ToActionResult();
    }
}
