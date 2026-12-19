using Microsoft.EntityFrameworkCore;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Support.Domain;

namespace TailorFit.Modules.Support.Infrastructure.Persistence;

/// <summary>
/// Account deletion (T41b). An open ticket is an active dispute or question, so it blocks deletion until resolved.
/// Resolved tickets stay as dispute records, linked only to the anonymised account.
/// </summary>
internal sealed class SupportAccountErasure(TailorFitDbContext db) : IAccountErasure
{
    public async Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default)
    {
        var open = await db.Set<SupportTicket>().AsNoTracking()
            .AnyAsync(t => t.UserId == userId && t.Status == TicketStatus.Open, ct);
        return open
            ? [new(AccountDeletionBlockerCodes.OpenSupportTickets, "You have an open support ticket. We need to resolve it first.")]
            : [];
    }

    public Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;

    public Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default) => Task.CompletedTask;
}
