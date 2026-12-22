namespace TailorFit.Modules.Audit.Contracts;

/// <summary>One audit entry as returned by <c>GET /api/admin/audit</c>.</summary>
public sealed record AuditEntryResponse(
    string Id,
    string ActorUserId,
    string Action,
    string SubjectType,
    string SubjectId,
    string Details,
    DateTimeOffset CreatedAtUtc,
    string? ActorEmail = null,
    string? SubjectEmail = null);

/// <summary>Query-string filters for the audit log; null means no filter.</summary>
public sealed record AuditFilter(string? Action, string? SubjectType, string? SubjectId, string? ActorUserId);
