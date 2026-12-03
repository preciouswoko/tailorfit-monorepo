using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using TailorFit.Api.Data;
using TailorFit.Api.Models;

namespace TailorFit.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private static readonly HashSet<string> SelfRegisterRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Customer", "Tailor", "Rider"
    };

    private readonly TailorFitDbContext _db;
    private readonly IConfiguration _config;
    private readonly PasswordHasher<User> _hasher = new();

    public AuthController(TailorFitDbContext db, IConfiguration config)
    {
        _db = db;
        _config = config;
    }

    [HttpPost("register")]
    public async Task<ActionResult<AuthResponse>> Register([FromBody] RegisterRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Email) || req.Password.Length < 8)
            return BadRequest(new { error = "Valid email and password (min 8 chars) required." });

        if (!SelfRegisterRoles.Contains(req.Role))
            return BadRequest(new { error = "Role must be Customer, Tailor, or Rider." });

        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        if (await _db.Users.AnyAsync(u => u.Email == normalizedEmail))
            return Conflict(new { error = "An account with that email already exists." });

        var user = new User
        {
            Email = normalizedEmail,
            FullName = req.FullName.Trim(),
            Role = SelfRegisterRoles.First(r => r.Equals(req.Role, StringComparison.OrdinalIgnoreCase))
        };
        user.PasswordHash = _hasher.HashPassword(user, req.Password);

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        var token = IssueJwt(user);
        return Created($"/api/users/{user.Id}", new AuthResponse(token, user.Id, user.Email, user.Role));
    }

    [HttpPost("login")]
    public async Task<ActionResult<AuthResponse>> Login([FromBody] LoginRequest req)
    {
        var normalizedEmail = req.Email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalizedEmail);
        if (user is null) return Unauthorized(new { error = "Invalid credentials." });

        var verified = _hasher.VerifyHashedPassword(user, user.PasswordHash, req.Password);
        if (verified == PasswordVerificationResult.Failed)
            return Unauthorized(new { error = "Invalid credentials." });

        return Ok(new AuthResponse(IssueJwt(user), user.Id, user.Email, user.Role));
    }

    [Authorize]
    [HttpPost("device-token")]
    public async Task<IActionResult> RegisterDeviceToken([FromBody] RegisterDeviceTokenRequest req)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(req.FcmToken))
            return BadRequest();

        var existing = await _db.DeviceTokens.FirstOrDefaultAsync(d => d.UserId == userId && d.FcmToken == req.FcmToken);
        if (existing is null)
        {
            _db.DeviceTokens.Add(new DeviceToken { UserId = userId, FcmToken = req.FcmToken, Platform = req.Platform });
        }
        else
        {
            existing.Platform = req.Platform;
            existing.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        await _db.SaveChangesAsync();
        return Ok(new { saved = true });
    }

    private string IssueJwt(User user)
    {
        var secret = _config["JWT_SECRET"] ?? throw new InvalidOperationException("JWT_SECRET is not configured.");
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim(JwtRegisteredClaimNames.Sub, user.Id)
        };

        var jwt = new JwtSecurityToken(
            issuer: _config["JWT_ISSUER"] ?? "tailorfit-api",
            audience: _config["JWT_AUDIENCE"] ?? "tailorfit-clients",
            claims: claims,
            expires: DateTime.UtcNow.AddDays(7),
            signingCredentials: creds
        );
        return new JwtSecurityTokenHandler().WriteToken(jwt);
    }
}
