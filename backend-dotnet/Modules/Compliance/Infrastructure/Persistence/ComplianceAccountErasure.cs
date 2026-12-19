using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Compliance.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Tailors.Contracts;

namespace TailorFit.Modules.Compliance.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b). Guarantors, next of kin, customer KYC (with its documents) and the admins' KYC
/// confirmation attachments are identity and due-diligence records: kept for 2 years after deletion in case of fraud or
/// an investigation, then deleted with their files. Blacklist entries are kept separately for fraud prevention and are
/// not tied to the account.
/// </summary>
internal sealed class ComplianceAccountErasure(
    TailorFitDbContext db, IObjectStorage storage, ITailorDirectory tailors, IRiderDirectory riders) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;

    public async Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var kycs = await db.Set<CustomerKyc>().AsNoTracking().Include(k => k.Documents).Where(k => k.UserId == userId).ToListAsync(ct);
        var guarantorIds = await db.Set<Guarantor>().AsNoTracking().Where(g => g.UserId == userId).Select(g => g.Id).ToListAsync(ct);

        // Admins attach confirmation files to the customer KYC, the guarantor, or the tailor or rider profile.
        var subjects = new List<(KycConfirmationSubjectType Type, string Id)>();
        subjects.AddRange(kycs.Select(k => (KycConfirmationSubjectType.Customer, k.Id)));
        subjects.AddRange(guarantorIds.Select(id => (KycConfirmationSubjectType.Guarantor, id)));
        if (await tailors.FindByUserAsync(userId, ct) is { } tailor) subjects.Add((KycConfirmationSubjectType.Tailor, tailor.TailorId));
        if (await riders.FindByUserAsync(userId, ct) is { } rider) subjects.Add((KycConfirmationSubjectType.Rider, rider.RiderId));

        var attachments = new List<KycConfirmationAttachment>();
        foreach (var group in subjects.GroupBy(s => s.Type))
        {
            var ids = group.Select(s => s.Id).ToList();
            attachments.AddRange(await db.Set<KycConfirmationAttachment>()
                .Where(a => a.SubjectType == group.Key && ids.Contains(a.SubjectId))
                .ToListAsync(ct));
        }

        var keys = kycs.SelectMany(k => k.Documents).Select(d => d.ObjectKey).Concat(attachments.Select(a => a.ObjectKey)).ToList();
        if (keys.Count > 0 && storage.IsConfigured)
            await storage.DeleteObjectsAsync(keys, ct);

        db.Set<KycConfirmationAttachment>().RemoveRange(attachments);
        await db.SaveChangesAsync(ct);
        await db.Set<CustomerKyc>().Where(k => k.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<Guarantor>().Where(g => g.UserId == userId).ExecuteDeleteAsync(ct);
        await db.Set<NextOfKin>().Where(n => n.UserId == userId).ExecuteDeleteAsync(ct);
    }
}
