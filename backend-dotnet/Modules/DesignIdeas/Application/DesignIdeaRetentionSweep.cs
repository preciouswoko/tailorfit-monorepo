using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.DesignIdeas.Application;

/// <summary>
/// Deletes design ideas that no order or custom request used once they are older than <see cref="DesignIdeaRetention"/>
/// (NDPA data minimisation, T41): first hides the idea, then deletes its fabric photo and concept images, then the row.
/// An idea an order used keeps its pictures, because the order shows them to the customer and tailor. If storage fails
/// the idea stays hidden and the next run retries it.
/// </summary>
public sealed class DesignIdeaRetentionSweep(IDesignIdeaRepository ideas, IObjectStorage storage, DesignIdeaRetention retention)
{
    public const int BatchSize = 100;
    public const int MaxPasses = 20;

    /// <summary>Deletes expired ideas in batches and returns how many it deleted.</summary>
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        // Without storage the files can't be deleted, so the rows that point at them stay until it is back.
        if (!storage.IsConfigured) return 0;

        var createdBefore = now.AddDays(-retention.Days);
        var deleted = 0;
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            var batch = await ideas.ListUnusedAsync(createdBefore, BatchSize, ct);
            foreach (var idea in batch)
            {
                if (!await ideas.TryExpireAsync(idea.Id, now, ct)) continue;
                await storage.DeleteObjectsAsync(idea.OwnedObjectKeys(), ct);
                await ideas.DeleteExpiredAsync(idea.Id, ct);
                deleted++;
            }
            if (batch.Count < BatchSize) break;
        }
        return deleted;
    }
}
