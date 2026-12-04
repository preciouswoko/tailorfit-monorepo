using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Audit.Domain;

namespace TailorFit.Modules.Audit.Application;

public interface IAuditRepository
{
    /// <summary>Adds the entry and saves it in the current request.</summary>
    Task AddAsync(AuditEntry entry, CancellationToken ct = default);

    Task<(IReadOnlyList<AuditEntry> Items, int Total)> ListAsync(
        AuditFilter filter, PageRequest page, CancellationToken ct = default);
}

/// <summary>Writes an entry for a decision that has already been saved. There is deliberately no update or delete.</summary>
public sealed class AuditLog(IAuditRepository entries, TimeProvider clock) : IAuditLog
{
    public async Task RecordAsync(
        string actorUserId, string action, string subjectType, string subjectId, string? details, CancellationToken ct = default)
    {
        var canonicalType = AuditSubjectTypes.Match(subjectType)
            ?? throw new InvalidOperationException(
                $"{subjectType} is not an audit subject type. Use {nameof(AuditSubjectTypes)}.");

        var entry = AuditEntry.Record(actorUserId, action, canonicalType, subjectId, details, clock.GetUtcNow());
        await entries.AddAsync(entry, ct);
    }
}

/// <summary>The admin audit screen: filtered, newest first.</summary>
public sealed class GetAuditEntries(IAuditRepository entries)
{
    public async Task<Result<PagedResponse<AuditEntryResponse>>> HandleAsync(
        string? action, string? subjectType, string? subjectId, string? actorUserId, PageRequest page, CancellationToken ct = default)
    {
        string? canonicalType = null;
        if (!string.IsNullOrWhiteSpace(subjectType))
        {
            canonicalType = AuditSubjectTypes.Match(subjectType);
            if (canonicalType is null)
                return Error.Validation($"subjectType must be one of {string.Join(", ", AuditSubjectTypes.All)}.");
        }

        var filter = new AuditFilter(
            Trimmed(action), canonicalType, Trimmed(subjectId), Trimmed(actorUserId));
        var (items, total) = await entries.ListAsync(filter, page, ct);

        return new PagedResponse<AuditEntryResponse>(
            items.Select(e => new AuditEntryResponse(
                e.Id, e.ActorUserId, e.Action, e.SubjectType, e.SubjectId, e.Details, e.CreatedAtUtc)).ToList(),
            page.Page, page.PageSize, total);
    }

    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
