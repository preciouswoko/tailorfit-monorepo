using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Compliance.Domain;

namespace TailorFit.Modules.Compliance.Application;

/// <summary>Checks values against active blacklist entries, normalizing each the way entries are stored.</summary>
public sealed class BlacklistChecker(IBlacklistRepository entries) : IBlacklist
{
    public Task<bool> IsBlacklistedAsync(BlacklistCheck check, CancellationToken ct = default)
    {
        var values = new List<(BlacklistKind, string)>();
        void Add(BlacklistKind kind, string? raw)
        {
            if (BlacklistEntry.Normalize(kind, raw) is { } value) values.Add((kind, value));
        }

        Add(BlacklistKind.Email, check.Email);
        Add(BlacklistKind.Phone, check.PhoneNumber);
        Add(BlacklistKind.Device, check.DeviceId);
        Add(BlacklistKind.IdNumber, check.IdNumber);
        Add(BlacklistKind.BankAccount, check.BankAccount);

        return values.Count == 0 ? Task.FromResult(false) : entries.AnyActiveAsync(values, ct);
    }
}

public sealed class AddBlacklistEntry(IBlacklistRepository entries, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<BlacklistEntryResponse>> HandleAsync(
        string adminUserId, CreateBlacklistEntryRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<BlacklistKind>(request.Kind, out var kind))
            return Error.Validation($"kind must be one of {WireEnum.Names<BlacklistKind>()}.");

        var (entry, error) = BlacklistEntry.Create(kind, request.Value, request.Reason, request.Evidence, adminUserId, clock.GetUtcNow());
        if (entry is null) return Error.Validation(error);

        entries.Add(entry);
        if (!await entries.TrySaveChangesAsync(ct))
            return Error.Conflict($"That {kind} is already blacklisted.");
        await audit.RecordAsync(
            adminUserId, AuditActions.BlacklistAdded, AuditSubjectTypes.Blacklist, entry.Id,
            $"kind: {entry.Kind}", ct);
        return BlacklistMapping.ToResponse(entry);
    }
}

public sealed class ListBlacklistEntries(IBlacklistRepository entries)
{
    public async Task<Result<PagedResponse<BlacklistEntryResponse>>> HandleAsync(
        string? kind, string? search, bool includeRemoved, PageRequest page, CancellationToken ct = default)
    {
        BlacklistKind? filter = null;
        if (!string.IsNullOrWhiteSpace(kind))
        {
            if (!WireEnum.TryParse<BlacklistKind>(kind, out var parsed))
                return Error.Validation($"kind must be one of {WireEnum.Names<BlacklistKind>()}.");
            filter = parsed;
        }

        var result = await entries.ListAsync(filter, string.IsNullOrWhiteSpace(search) ? null : search.Trim(), includeRemoved, page, ct);
        return new PagedResponse<BlacklistEntryResponse>(
            result.Items.Select(BlacklistMapping.ToResponse).ToList(), result.Page, result.PageSize, result.Total);
    }
}

/// <summary>Lifts an entry. It stays in the list (includeRemoved) with who lifted it and why.</summary>
public sealed class LiftBlacklistEntry(IBlacklistRepository entries, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<BlacklistEntryResponse>> HandleAsync(
        string adminUserId, string entryId, RemoveBlacklistEntryRequest request, CancellationToken ct = default)
    {
        if (!BlacklistEntry.IsValidReason(request.Reason))
            return Error.Validation($"reason is required (max {BlacklistEntry.MaxReasonLength} characters).");

        var entry = await entries.FindAsync(entryId, ct);
        if (entry is null) return Error.NotFound();
        if (!entry.IsActive) return Error.Conflict("This entry was already removed.");

        entry.Lift(adminUserId, request.Reason!, clock.GetUtcNow());
        if (!await entries.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        await audit.RecordAsync(
            adminUserId, AuditActions.BlacklistRemoved, AuditSubjectTypes.Blacklist, entry.Id,
            $"kind: {entry.Kind}", ct);
        return BlacklistMapping.ToResponse(entry);
    }
}

internal static class BlacklistMapping
{
    public static BlacklistEntryResponse ToResponse(BlacklistEntry e) => new(
        e.Id, e.Kind.ToString(), e.Value, e.Reason, e.Evidence, e.CreatedBy, e.CreatedAtUtc, e.RemovedBy, e.RemovedAtUtc, e.RemovalReason);
}
