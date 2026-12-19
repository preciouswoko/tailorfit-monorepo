using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Application;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.DesignIdeas.Domain;
using TailorFit.Modules.Identity.Contracts;

namespace TailorFit.Modules.DesignIdeas.Infrastructure.Persistence;

/// <summary>Account deletion (T41b): every design idea goes, with its fabric photo and concept images.</summary>
internal sealed class DesignIdeaAccountErasure(TailorFitDbContext db, IObjectStorage storage) : IAccountErasure
{
    public Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<AccountDeletionBlocker>>([]);

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        var ideas = await db.Set<DesignIdea>().AsNoTracking().Where(i => i.CustomerUserId == userId).ToListAsync(ct);
        if (ideas.Count == 0) return;
        if (storage.IsConfigured)
            await storage.DeleteObjectsAsync(ideas.SelectMany(i => i.OwnedObjectKeys()).ToList(), ct);
        await db.Set<DesignIdea>().Where(i => i.CustomerUserId == userId).ExecuteDeleteAsync(ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
