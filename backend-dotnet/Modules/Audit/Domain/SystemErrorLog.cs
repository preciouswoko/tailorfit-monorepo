namespace TailorFit.Modules.Audit.Domain;

/// <summary>
/// Recorded API, worker, or mobile client error so admins can diagnose incidents and see who was affected.
/// Never stores passwords, tokens, handover codes, or body measurements.
/// </summary>
public sealed class SystemErrorLog
{
    public const int MaxSourceLength = 24;
    public const int MaxSeverityLength = 16;
    public const int MaxMethodLength = 16;
    public const int MaxRouteLength = 240;
    public const int MaxErrorTypeLength = 120;
    public const int MaxMessageLength = 1000;
    public const int MaxTraceIdLength = 120;
    public const int MaxUserIdLength = 64;
    public const int MaxEmailLength = 256;
    public const int MaxRoleLength = 32;
    public const int MaxPlatformLength = 64;
    public const int MaxAppVersionLength = 40;

    public string Id { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public string Source { get; private set; } = "Api";
    public string Severity { get; private set; } = "Error";
    public int? StatusCode { get; private set; }
    public string? Method { get; private set; }
    public string? Route { get; private set; }
    public string? ErrorType { get; private set; }
    public string Message { get; private set; } = string.Empty;
    public string? TraceId { get; private set; }
    public string? UserId { get; private set; }
    public string? UserEmail { get; private set; }
    public string? UserRole { get; private set; }
    public string? Platform { get; private set; }
    public string? AppVersion { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }
    public string? ResolvedByUserId { get; private set; }

    private SystemErrorLog() { }

    public static SystemErrorLog Create(
        DateTimeOffset occurredAtUtc,
        string source,
        string severity,
        int? statusCode,
        string? method,
        string? route,
        string? errorType,
        string message,
        string? traceId,
        string? userId,
        string? userEmail,
        string? userRole,
        string? platform,
        string? appVersion)
    {
        return new SystemErrorLog
        {
            Id = $"ERR-{Guid.NewGuid():N}"[..16].ToUpperInvariant(),
            OccurredAtUtc = occurredAtUtc,
            Source = Cut(string.IsNullOrWhiteSpace(source) ? "Api" : source.Trim(), MaxSourceLength)!,
            Severity = Cut(string.IsNullOrWhiteSpace(severity) ? "Error" : severity.Trim(), MaxSeverityLength)!,
            StatusCode = statusCode,
            Method = Cut(method, MaxMethodLength),
            Route = Cut(route, MaxRouteLength),
            ErrorType = Cut(errorType, MaxErrorTypeLength),
            Message = Cut(string.IsNullOrWhiteSpace(message) ? "An error occurred." : message.Trim(), MaxMessageLength)!,
            TraceId = Cut(traceId, MaxTraceIdLength),
            UserId = Cut(userId, MaxUserIdLength),
            UserEmail = Cut(userEmail, MaxEmailLength),
            UserRole = Cut(userRole, MaxRoleLength),
            Platform = Cut(platform, MaxPlatformLength),
            AppVersion = Cut(appVersion, MaxAppVersionLength),
        };
    }

    public bool Resolve(string adminUserId, DateTimeOffset now)
    {
        if (ResolvedAtUtc is not null) return false;
        ResolvedAtUtc = now;
        ResolvedByUserId = Cut(adminUserId, MaxUserIdLength);
        return true;
    }

    private static string? Cut(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length > max ? trimmed[..max] : trimmed;
    }
}
