using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// Records consent to a purpose under the policy version the user was shown. The version must be the current one,
/// so the app always shows the latest policy. Granting again under the same version is harmless.
/// </summary>
public sealed class GrantConsent(IConsentRepository consents, TimeProvider clock)
{
    public async Task<Result<ConsentResponse>> HandleAsync(string userId, GrantConsentRequest request, CancellationToken ct = default)
    {
        var current = ConsentPolicies.CurrentVersionOf(request.Purpose ?? string.Empty);
        if (current is null)
            return Error.Validation("Unknown consent purpose.");
        if (!string.Equals(request.PolicyVersion, current, StringComparison.Ordinal))
            return Error.Validation($"Policy version {request.PolicyVersion} is not current; show the user version {current}.");

        var active = await consents.ListActiveAsync(userId, ct);
        var existing = active.FirstOrDefault(c => c.Purpose == request.Purpose && c.PolicyVersion == current);
        if (existing is not null)
            return new ConsentResponse(existing.Purpose, existing.PolicyVersion, existing.GrantedAtUtc);

        var now = clock.GetUtcNow();
        foreach (var older in active.Where(c => c.Purpose == request.Purpose))
            older.Withdraw(now);

        var record = ConsentRecord.Grant(userId, request.Purpose!, current, now);
        consents.Add(record);
        await consents.SaveChangesAsync(ct);
        return new ConsentResponse(record.Purpose, record.PolicyVersion, record.GrantedAtUtc);
    }
}

/// <summary>Withdraws the caller's consent to a purpose. The record is kept, stamped with the withdrawal time.</summary>
public sealed class WithdrawConsent(IConsentRepository consents, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string purpose, CancellationToken ct = default)
    {
        if (ConsentPolicies.CurrentVersionOf(purpose) is null)
            return Error.NotFound();

        var now = clock.GetUtcNow();
        foreach (var record in (await consents.ListActiveAsync(userId, ct)).Where(c => c.Purpose == purpose))
            record.Withdraw(now);

        await consents.SaveChangesAsync(ct);
        return true;
    }
}

/// <summary><see cref="IConsentRegistry"/> for other modules.</summary>
public sealed class ConsentRegistry(IConsentRepository consents) : IConsentRegistry
{
    public async Task<bool> HasCurrentConsentAsync(string userId, string purpose, CancellationToken ct = default)
    {
        var current = ConsentPolicies.CurrentVersionOf(purpose);
        if (current is null) return false;

        var active = await consents.ListActiveAsync(userId, ct);
        return active.Any(c => c.Purpose == purpose && c.PolicyVersion == current);
    }
}
