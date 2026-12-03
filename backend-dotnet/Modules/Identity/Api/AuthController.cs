using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.Modules.Identity.Application;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.Identity.Api;

[ApiController]
[Route("api/auth")]
public sealed class AuthController(RegisterUser registerUser, LoginUser loginUser) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken ct)
    {
        var result = await registerUser.HandleAsync(request, ct);
        return result.IsSuccess
            ? Created($"/api/users/{result.Value!.UserId}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken ct)
    {
        var result = await loginUser.HandleAsync(request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }
}
