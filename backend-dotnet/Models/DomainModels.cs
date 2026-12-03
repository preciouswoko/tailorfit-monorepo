using System.ComponentModel.DataAnnotations;

namespace TailorFit.Api.Models;

// --- Entities (PostgreSQL via EF Core) ---

public class User
{
    [Key]
    public string Id { get; set; } = $"USR-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string Email { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string Role { get; set; } = "Customer"; // Customer | Tailor | Rider | Admin
    public string PasswordHash { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class DeviceToken
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string UserId { get; set; } = string.Empty;
    public string FcmToken { get; set; } = string.Empty;
    public string Platform { get; set; } = "android";
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class ScanJob
{
    [Key]
    public string Id { get; set; } = $"SCN-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; set; } = string.Empty;
    public double HeightCm { get; set; }
    public double? WeightKg { get; set; }
    public string FrontObjectKey { get; set; } = string.Empty;
    public string SideObjectKey { get; set; } = string.Empty;
    public string Status { get; set; } = "AwaitingUpload"; // AwaitingUpload | Processing | Completed | Failed
    public bool IsEstimate { get; set; } = true;
    public string? Method { get; set; }
    public string? AvatarGlbUrl { get; set; }
    public string? MeasurementsJson { get; set; }
    public string? ErrorMessage { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; set; }
}

public class SupportTicket
{
    [Key]
    public string Id { get; set; } = $"TKT-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; set; } = string.Empty;
    public string Role { get; set; } = "Customer";
    public string? OrderId { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string? ResolutionNote { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public class NotificationRecord
{
    [Key]
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..12];
    public string? UserId { get; set; }
    public string TargetRole { get; set; } = "All";
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool Read { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

// --- DTOs ---

public record RegisterRequest(string Email, string Password, string FullName, string Role);
public record LoginRequest(string Email, string Password);
public record AuthResponse(string Token, string UserId, string Email, string Role);
public record RegisterDeviceTokenRequest(string FcmToken, string Platform);

public record CreateScanRequest(double HeightCm, double? WeightKg);
public record CreateScanResponse(string ScanId, string FrontUploadUrl, string SideUploadUrl, string Status);

public record BodyMeasurements(
    double ChestCm,
    double WaistCm,
    double HipsCm,
    double ShoulderCm,
    double SleeveCm,
    double NeckCm,
    double InseamCm
);

public record ScanCompleteWebhook(
    string ScanId,
    string UserId,
    string Status,
    bool IsEstimate,
    string? Method,
    string? AvatarGlbUrl,
    BodyMeasurements? Measurements,
    string? ErrorMessage
);

public record BroadcastNotificationRequest(string TargetRole, string Title, string Body, bool SendEmail = false);

public record NotificationPayload(string Id, string TargetRole, string Title, string Body, DateTimeOffset CreatedAtUtc);

public record CreateTicketRequest(string? OrderId, string Subject, string Description);
public record ResolveTicketRequest(string Action, string ResolutionNote);
