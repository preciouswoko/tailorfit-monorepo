using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Application;

/// <summary>A handover photo still in storage, with the order it belongs to.</summary>
public sealed record HandoverPhoto(string HandoverId, string OrderId, string PhotoObjectKey, DateTimeOffset RecordedAtUtc);

/// <summary>Where the sweep got to, so photos that must be kept don't block the ones behind them.</summary>
public sealed record HandoverPhotoCursor(DateTimeOffset RecordedAtUtc, string HandoverId);

public interface IHandoverPhotoStore
{
    /// <summary>Untracked, oldest first: handovers with a photo recorded before <paramref name="recordedBefore"/>, after <paramref name="after"/>.</summary>
    Task<IReadOnlyList<HandoverPhoto>> ListAsync(DateTimeOffset recordedBefore, HandoverPhotoCursor? after, int limit, CancellationToken ct = default);

    /// <summary>Clears the photo key and records when it was deleted.</summary>
    Task MarkDeletedAsync(IReadOnlyCollection<string> handoverIds, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>
/// Deletes handover photos 90 days after their order ended (Completed or Cancelled), as Precious decided in the T41
/// review. Photos are kept while the order is still running or disputed, and while any <see cref="IHandoverPhotoHold"/>
/// holds the order (an open support ticket or an unpaid fabric damage invoice), because they are evidence. The
/// handover record itself stays: it is part of the order's custody history.
/// </summary>
public sealed class HandoverPhotoRetentionSweep(
    IHandoverPhotoStore store, IOrderWorkflow orders, IEnumerable<IHandoverPhotoHold> holds, IObjectStorage storage)
{
    public static readonly TimeSpan Retention = TimeSpan.FromDays(90);
    public const int BatchSize = 100;
    public const int MaxPasses = 50;
    private static readonly HashSet<string> EndedStatuses = new(StringComparer.Ordinal) { "Completed", "Cancelled" };

    /// <summary>Deletes the photos that are due and returns how many it deleted.</summary>
    public async Task<int> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        if (!storage.IsConfigured) return 0;

        var endedBefore = now - Retention;
        var deleted = 0;
        HandoverPhotoCursor? cursor = null;
        for (var pass = 0; pass < MaxPasses; pass++)
        {
            // An order ends after its handovers, so only photos older than the retention period can be due.
            var batch = await store.ListAsync(endedBefore, cursor, BatchSize, ct);
            if (batch.Count == 0) break;
            cursor = new HandoverPhotoCursor(batch[^1].RecordedAtUtc, batch[^1].HandoverId);

            var due = await DueAsync(batch, endedBefore, ct);
            if (due.Count > 0)
            {
                await storage.DeleteObjectsAsync(due.Select(p => p.PhotoObjectKey).ToList(), ct);
                await store.MarkDeletedAsync(due.Select(p => p.HandoverId).ToList(), now, ct);
                deleted += due.Count;
            }
            if (batch.Count < BatchSize) break;
        }
        return deleted;
    }

    private async Task<List<HandoverPhoto>> DueAsync(IReadOnlyList<HandoverPhoto> batch, DateTimeOffset endedBefore, CancellationToken ct)
    {
        var orderIds = batch.Select(p => p.OrderId).Distinct(StringComparer.Ordinal).ToList();
        var ended = (await orders.FindManyForPaymentAsync(orderIds, ct))
            .Where(o => EndedStatuses.Contains(o.Status) && o.LastChangedAtUtc is { } changed && changed <= endedBefore)
            .Select(o => o.OrderId)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var hold in holds)
        {
            if (ended.Count == 0) break;
            ended.ExceptWith(await hold.HeldOrderIdsAsync(ended.ToList(), ct));
        }
        return batch.Where(p => ended.Contains(p.OrderId)).ToList();
    }
}
