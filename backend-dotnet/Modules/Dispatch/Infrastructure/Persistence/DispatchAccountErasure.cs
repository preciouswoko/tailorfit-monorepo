using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Dispatch.Domain;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Orders.Contracts;

namespace TailorFit.Modules.Dispatch.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b). A rider with a trip under way can't delete their account until it's finished. A customer's
/// trips stay as delivery records but lose the exact pins; their handover PIN setting goes. Handover photos follow
/// the normal 90-day schedule, because they are evidence for disputes.
/// </summary>
internal sealed class DispatchAccountErasure(TailorFitDbContext db, IOrderWorkflow orders) : IAccountErasure
{
    public async Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default)
    {
        var active = await db.Set<DeliveryLeg>().AsNoTracking()
            .AnyAsync(l => (l.RiderUserId == userId && l.Status == LegStatus.Assigned)
                || (l.GoodsWithRiderUserId == userId && l.Status != LegStatus.Completed && l.Status != LegStatus.Cancelled), ct);
        return active
            ? [new(AccountDeletionBlockerCodes.ActiveTrips, "You have a trip under way. Finish it first.")]
            : [];
    }

    public async Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default)
    {
        await db.Set<CustomerHandoverSettings>().Where(s => s.CustomerUserId == userId).ExecuteDeleteAsync(ct);

        var orderIds = await orders.ListCustomerOrderIdsAsync(userId, ct);
        if (orderIds.Count == 0) return;
        var legs = await db.Set<DeliveryLeg>()
            .Include(l => l.Handovers)
            .Where(l => orderIds.Contains(l.OrderId))
            .ToListAsync(ct);
        foreach (var leg in legs) leg.BlurLocations();
        await db.SaveChangesAsync(ct);
    }

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
