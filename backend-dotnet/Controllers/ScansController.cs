using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TailorFit.Api.Data;
using TailorFit.Api.Models;
using TailorFit.Api.Services;

namespace TailorFit.Api.Controllers;

[ApiController]
[Route("api/scans")]
public class ScansController : ControllerBase
{
    private readonly TailorFitDbContext _db;
    private readonly IR2StorageService _r2;
    private readonly INotificationService _notifications;
    private readonly IHttpClientFactory _httpFactory;
    private readonly IConfiguration _config;

    public ScansController(
        TailorFitDbContext db,
        IR2StorageService r2,
        INotificationService notifications,
        IHttpClientFactory httpFactory,
        IConfiguration config)
    {
        _db = db;
        _r2 = r2;
        _notifications = notifications;
        _httpFactory = httpFactory;
        _config = config;
    }

    [Authorize]
    [HttpPost]
    public async Task<ActionResult<CreateScanResponse>> CreateScan([FromBody] CreateScanRequest request)
    {
        if (request.HeightCm is < 100 or > 250)
            return BadRequest(new { error = "HeightCm must be between 100 and 250." });

        if (!_r2.IsConfigured)
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Cloudflare R2 storage is not configured." });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var scan = new ScanJob
        {
            UserId = userId,
            HeightCm = request.HeightCm,
            WeightKg = request.WeightKg
        };
        scan.FrontObjectKey = $"uploads/{scan.Id}/front.jpg";
        scan.SideObjectKey = $"uploads/{scan.Id}/side.jpg";

        _db.ScanJobs.Add(scan);
        await _db.SaveChangesAsync();

        var frontUrl = _r2.CreatePresignedPutUrl(scan.FrontObjectKey, "image/jpeg");
        var sideUrl = _r2.CreatePresignedPutUrl(scan.SideObjectKey, "image/jpeg");

        return Created($"/api/scans/{scan.Id}", new CreateScanResponse(scan.Id, frontUrl, sideUrl, scan.Status));
    }

    [Authorize]
    [HttpPost("{scanId}/dispatch")]
    public async Task<IActionResult> DispatchScan(string scanId)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        var scan = await _db.ScanJobs.FirstOrDefaultAsync(s => s.Id == scanId && s.UserId == userId);
        if (scan is null) return NotFound();
        if (scan.Status != "AwaitingUpload") return Conflict(new { error = $"Scan is already {scan.Status}." });

        var modalUrl = _config["MODAL_SCAN_ENDPOINT"];
        var modalToken = _config["MODAL_API_TOKEN"];
        var apiPublic = _config["API_PUBLIC_URL"] ?? "http://api:8080";

        if (string.IsNullOrWhiteSpace(modalUrl))
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "MODAL_SCAN_ENDPOINT is not configured." });

        scan.Status = "Processing";
        await _db.SaveChangesAsync();

        var client = _httpFactory.CreateClient();
        if (!string.IsNullOrWhiteSpace(modalToken))
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", modalToken);

        var body = JsonSerializer.Serialize(new
        {
            scan_id = scan.Id,
            user_id = scan.UserId,
            height_cm = scan.HeightCm,
            weight_kg = scan.WeightKg,
            front_image_url = _r2.CreatePresignedGetUrl(scan.FrontObjectKey),
            side_image_url = _r2.CreatePresignedGetUrl(scan.SideObjectKey),
            callback_url = $"{apiPublic.TrimEnd('/')}/api/scans/{scan.Id}/complete"
        });

        using var resp = await client.PostAsync(modalUrl, new StringContent(body, Encoding.UTF8, "application/json"));
        if (!resp.IsSuccessStatusCode)
        {
            scan.Status = "Failed";
            scan.ErrorMessage = $"Worker dispatch returned {(int)resp.StatusCode}";
            await _db.SaveChangesAsync();
            return StatusCode(StatusCodes.Status502BadGateway, new { error = scan.ErrorMessage });
        }

        return Accepted(new { scanId = scan.Id, status = scan.Status });
    }

    [AllowAnonymous]
    [HttpPost("{scanId}/complete")]
    public async Task<IActionResult> CompleteScan(string scanId)
    {
        var secret = _config["MODAL_WEBHOOK_HMAC_SECRET"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "Webhook verification secret is not configured (fail-closed)." });
        }

        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var rawBody = await reader.ReadToEndAsync();

        var timestamp = Request.Headers["X-TailorFit-Timestamp"].FirstOrDefault();
        var signature = Request.Headers["X-TailorFit-Signature"].FirstOrDefault();
        if (!HmacVerifier.Verify(timestamp, signature, rawBody, secret))
            return Unauthorized(new { error = "Invalid or expired HMAC signature." });

        var payload = JsonSerializer.Deserialize<ScanCompleteWebhook>(rawBody, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });
        if (payload is null) return BadRequest(new { error = "Invalid JSON payload." });
        if (!string.Equals(payload.ScanId, scanId, StringComparison.Ordinal))
            return BadRequest(new { error = "URL scanId does not match body scanId." });

        var scan = await _db.ScanJobs.FirstOrDefaultAsync(s => s.Id == scanId);
        if (scan is null) return NotFound();
        if (scan.Status is "Completed" or "Failed")
            return Conflict(new { error = "Scan already finalized (replay rejected)." });

        scan.Status = payload.Status;
        scan.IsEstimate = payload.IsEstimate;
        scan.Method = payload.Method;
        scan.AvatarGlbUrl = payload.AvatarGlbUrl;
        scan.MeasurementsJson = payload.Measurements is null ? null : JsonSerializer.Serialize(payload.Measurements);
        scan.ErrorMessage = payload.ErrorMessage;
        scan.CompletedAtUtc = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync();

        var title = payload.Status != "Completed"
            ? "Body Scan Needs Retry"
            : payload.IsEstimate
                ? "Estimated Measurements Ready"
                : "Your TailorFit 3D Body Scan is Ready";

        var message = payload.Status != "Completed"
            ? $"Scan {scanId} could not be processed: {payload.ErrorMessage}"
            : payload.IsEstimate
                ? $"Height-based measurement estimates for scan {scanId} are ready. Please verify or adjust before ordering."
                : $"Scan {scanId} completed with 3D measurements.";

        await _notifications.NotifyUserAsync(scan.UserId, "Customer", title, message, sendEmail: true);
        await _notifications.NotifyRoleAsync("Admin", $"Scan {scanId} {payload.Status}", $"User {scan.UserId} scan finished.");
        return Ok(new { scanId, status = scan.Status, isEstimate = scan.IsEstimate });
    }
}
