using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Measurement.Domain;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Payments.Contracts;

namespace TailorFit.Modules.Measurement.Application;

public interface IScanQuotaRepository
{
    /// <summary>Slots the user holds this month (not released).</summary>
    Task<IReadOnlyList<int>> ListHeldSlotsAsync(string userId, string monthKey, CancellationToken ct = default);

    /// <summary>Scans counted this month (not released), with or without a slot.</summary>
    Task<int> CountUsedAsync(string userId, string monthKey, CancellationToken ct = default);

    Task<IReadOnlyList<ScanQuotaGrant>> ListGrantsAsync(string userId, string monthKey, CancellationToken ct = default);

    Task<ScanQuotaOverride?> FindOverrideAsync(string userId, CancellationToken ct = default);

    /// <summary>The use a scan holds, tracked, or null.</summary>
    Task<ScanQuotaUse?> FindHeldForScanAsync(string scanId, CancellationToken ct = default);

    void Add(ScanQuotaUse use);
    void Add(ScanQuotaGrant grant);
    void Add(ScanQuotaOverride quotaOverride);
    void Remove(ScanQuotaOverride quotaOverride);

    /// <summary>Saves everything pending in the unit of work, or returns false when a slot was taken meanwhile.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>What a user may still scan this month: Premium is unlimited; free users get the monthly allowance plus grants.</summary>
public sealed record ScanAllowance(
    bool IsPremium,
    IReadOnlyList<ScanQuotaGrant> Grants,
    int FreeScansPerMonth,
    IReadOnlyList<int> HeldSlots,
    int UsedAll,
    DateTimeOffset ResetsAtUtc,
    int? MonthlyLimitOverride = null)
{
    public int ExtraScans => Grants.Sum(g => g.ExtraScans);

    public int Allowance => FreeScansPerMonth + ExtraScans;
    public int? Remaining => IsPremium ? null : Math.Max(0, Allowance - HeldSlots.Count);

    /// <summary>The lowest free slot, or null when none is left.</summary>
    public int? NextSlot()
    {
        for (var slot = 1; slot <= Allowance; slot++)
            if (!HeldSlots.Contains(slot)) return slot;
        return null;
    }

    public ScanQuotaResponse ToResponse() =>
        new(IsPremium, FreeScansPerMonth, ExtraScans, IsPremium ? UsedAll : HeldSlots.Count, Remaining, ResetsAtUtc);
}

public sealed class ScanQuotaCalculator(IScanQuotaRepository quota, IPremiumAccess premium)
{
    public async Task<ScanAllowance> GetAsync(string userId, DateTimeOffset now, CancellationToken ct = default)
    {
        var access = await premium.GetAsync(userId, ct);
        var month = ScanMonth.Key(now);
        var userOverride = await quota.FindOverrideAsync(userId, ct);
        var grants = await quota.ListGrantsAsync(userId, month, ct);
        var slots = await quota.ListHeldSlotsAsync(userId, month, ct);
        var used = await quota.CountUsedAsync(userId, month, ct);
        var monthlyBase = userOverride?.MonthlyScans ?? access.FreeScansPerMonth;
        return new ScanAllowance(access.IsPremium, grants, monthlyBase, slots, used, ScanMonth.NextReset(now), userOverride?.MonthlyScans);
    }
}

public sealed class GetMyScanQuota(ScanQuotaCalculator calculator, TimeProvider clock)
{
    public async Task<ScanQuotaResponse> HandleAsync(string userId, CancellationToken ct = default) =>
        (await calculator.GetAsync(userId, clock.GetUtcNow(), ct)).ToResponse();
}

internal static class ScanQuotaGrantMapper
{
    public static ScanQuotaGrantResponse ToResponse(this ScanQuotaGrant g) =>
        new(g.Id, g.UserId, g.MonthKey, g.ExtraScans, g.Reason, g.GrantedByUserId, g.CreatedAtUtc);
}

public sealed class GetUserScanQuota(ScanQuotaCalculator calculator, IUserDirectory users, TimeProvider clock)
{
    public async Task<Result<AdminScanQuotaResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        if (await users.GetRoleAsync(userId, ct) is null) return Error.NotFound();
        var allowance = await calculator.GetAsync(userId, clock.GetUtcNow(), ct);
        return new AdminScanQuotaResponse(userId, allowance.ToResponse(), allowance.Grants.Select(g => g.ToResponse()).ToList(), allowance.MonthlyLimitOverride);
    }
}

/// <summary>Support gives a user extra scans for this month (audit-logged), and the user is told.</summary>
public sealed class GrantScanQuota(
    IScanQuotaRepository quota,
    GetUserScanQuota read,
    IUserDirectory users,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminScanQuotaResponse>> HandleAsync(
        string adminUserId, string userId, GrantScanQuotaRequest request, CancellationToken ct = default)
    {
        if (request.ExtraScans is not { } extra || extra is < 1 or > ScanQuotaGrant.MaxExtraScans)
            return Error.Validation($"extraScans must be 1 to {ScanQuotaGrant.MaxExtraScans}.");
        if (!ScanQuotaGrant.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {ScanQuotaGrant.MaxReasonLength} characters.");
        var role = await users.GetRoleAsync(userId, ct);
        if (role is null) return Error.NotFound();

        var grant = ScanQuotaGrant.Create(userId, extra, request.Reason!, adminUserId, clock.GetUtcNow());
        quota.Add(grant);
        if (!await quota.TrySaveChangesAsync(ct)) return Error.Conflict("The grant could not be saved. Try again.");

        await audit.RecordAsync(adminUserId, AuditActions.ScanQuotaGranted, AuditSubjectTypes.ScanQuota, grant.Id,
            $"user={userId}; month={grant.MonthKey}; extraScans={extra}; reason={grant.Reason}", ct);
        await notifications.NotifyUserAsync(userId, role, "Extra scans added",
            $"We've added {extra} extra {(extra == 1 ? "scan" : "scans")} to your account for this month.", ct: ct);
        var result = await read.HandleAsync(userId, ct);
        return result.IsSuccess ? result.Value! : result.Error!;
    }
}

/// <summary>Sets or clears a recurring monthly scan limit override for one user (audit-logged).</summary>
public sealed class SetUserMonthlyScanLimit(
    IScanQuotaRepository quota,
    GetUserScanQuota read,
    IUserDirectory users,
    INotificationPublisher notifications,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminScanQuotaResponse>> HandleAsync(
        string adminUserId, string userId, SetMonthlyScanLimitRequest request, CancellationToken ct = default)
    {
        if (request.MonthlyScans is { } limit && limit is < 0 or > ScanQuotaOverride.MaxMonthlyScans)
            return Error.Validation($"monthlyScans must be 0 to {ScanQuotaOverride.MaxMonthlyScans}.");
        if (!ScanQuotaOverride.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {ScanQuotaOverride.MaxReasonLength} characters.");
        var role = await users.GetRoleAsync(userId, ct);
        if (role is null) return Error.NotFound();

        var now = clock.GetUtcNow();
        var existing = await quota.FindOverrideAsync(userId, ct);
        if (request.MonthlyScans is null)
        {
            if (existing is not null) quota.Remove(existing);
        }
        else if (existing is null)
        {
            quota.Add(ScanQuotaOverride.Create(userId, request.MonthlyScans.Value, request.Reason!, adminUserId, now));
        }
        else
        {
            existing.Update(request.MonthlyScans.Value, request.Reason!, adminUserId, now);
        }

        if (!await quota.TrySaveChangesAsync(ct))
            return Error.Conflict("The monthly scan limit could not be saved. Try again.");

        var limitText = request.MonthlyScans?.ToString() ?? "default";
        await audit.RecordAsync(adminUserId, AuditActions.ScanQuotaMonthlyLimitSet, AuditSubjectTypes.ScanQuota, userId,
            $"user={userId}; monthlyScans={limitText}; reason={request.Reason!.Trim()}", ct);
        if (request.MonthlyScans is { } newLimit)
        {
            await notifications.NotifyUserAsync(userId, role, "Monthly scan limit updated",
                $"Your monthly Quick Scan allowance is now {newLimit} scans per month.", ct: ct);
        }

        var result = await read.HandleAsync(userId, ct);
        return result.IsSuccess ? result.Value! : result.Error!;
    }
}
