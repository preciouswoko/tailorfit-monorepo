namespace TailorFit.Modules.Audit.Contracts;

public sealed record ErrorLogResponse(
    string Id,
    DateTimeOffset OccurredAtUtc,
    string Source,
    string Severity,
    int? StatusCode,
    string? Method,
    string? Route,
    string? ErrorType,
    string Message,
    string? TraceId,
    string? UserId,
    string? UserEmail,
    string? UserRole,
    string? Platform,
    string? AppVersion,
    DateTimeOffset? ResolvedAtUtc,
    string? ResolvedByUserId);

public sealed record ErrorLogSummaryResponse(
    int Last24Hours,
    int Unresolved,
    int ServerErrors24h,
    int AuthErrors24h,
    int AffectedUsers24h);

public sealed record ReportClientErrorRequest(
    string? Source,
    string? Route,
    string? ErrorType,
    string Message,
    int? StatusCode = null,
    string? UserEmail = null,
    string? Platform = null,
    string? AppVersion = null);
