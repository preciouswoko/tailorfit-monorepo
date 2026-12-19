using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Support.Application;
using TailorFit.Modules.Support.Contracts;
using TailorFit.Modules.Support.Domain;

namespace TailorFit.Modules.Support.Infrastructure.Persistence;

internal sealed class SupportTicketConfiguration : IEntityTypeConfiguration<SupportTicket>
{
    public void Configure(EntityTypeBuilder<SupportTicket> builder)
    {
        builder.ToTable("SupportTickets");
        builder.HasKey(t => t.Id);
        builder.HasIndex(t => t.UserId);
        builder.HasIndex(t => t.OrderId);
        builder.HasIndex(t => new { t.Status, t.CreatedAtUtc });
        builder.Property(t => t.ResolvedByUserId).HasMaxLength(64);
        builder.Property<uint>("Version").IsRowVersion();
    }
}

internal sealed class TicketRepository(TailorFitDbContext db) : ITicketRepository, ISupportStats
{
    private DbSet<SupportTicket> Tickets => db.Set<SupportTicket>();

    public Task<int> CountOpenAsync(CancellationToken ct = default) =>
        Tickets.CountAsync(t => t.Status == TicketStatus.Open, ct);

    public async Task<IReadOnlyList<SupportTicket>> ListAsync(string? ownerUserId, string? role, int limit, CancellationToken ct = default)
    {
        var query = Tickets.AsNoTracking();
        if (ownerUserId is not null)
            query = query.Where(t => t.UserId == ownerUserId);
        if (role is not null)
            query = query.Where(t => t.Role.ToLower() == role.ToLower());

        return await query.OrderByDescending(t => t.CreatedAtUtc).Take(limit).ToListAsync(ct);
    }

    public async Task<(IReadOnlyList<SupportTicket> Items, int Total)> SearchAsync(TicketQuery query, CancellationToken ct = default)
    {
        var tickets = Tickets.AsNoTracking();
        if (query.Status is not null) tickets = tickets.Where(t => t.Status == query.Status);
        if (query.Role is not null) tickets = tickets.Where(t => t.Role == query.Role);
        if (query.OrderId is not null) tickets = tickets.Where(t => t.OrderId == query.OrderId);
        if (query.Term is not null)
        {
            var lowered = query.Term.ToLowerInvariant();
            var people = query.RequesterUserIds ?? Array.Empty<string>();
            tickets = tickets.Where(t => t.Id.ToLower().Contains(lowered)
                || t.Subject.ToLower().Contains(lowered)
                || t.Description.ToLower().Contains(lowered)
                || people.Contains(t.UserId));
        }

        var total = await tickets.CountAsync(ct);
        var items = await tickets
            .OrderBy(t => t.Status == TicketStatus.Open ? 0 : 1)
            .ThenByDescending(t => t.CreatedAtUtc).ThenBy(t => t.Id)
            .Skip(query.Page.Skip).Take(query.Page.PageSize)
            .ToListAsync(ct);
        return (items, total);
    }

    public Task<SupportTicket?> FindAsync(string ticketId, CancellationToken ct = default) =>
        Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct);

    public void Add(SupportTicket ticket) => Tickets.Add(ticket);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);

    public async Task<bool> TrySaveChangesAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return false;
        }
    }
}

/// <summary>An open ticket about an order keeps that order's handover photos (T41): they may be evidence.</summary>
internal sealed class OpenTicketHandoverPhotoHold(TailorFitDbContext db) : IHandoverPhotoHold
{
    public async Task<IReadOnlySet<string>> HeldOrderIdsAsync(IReadOnlyCollection<string> orderIds, CancellationToken ct = default) =>
        (await db.Set<SupportTicket>().AsNoTracking()
            .Where(t => t.OrderId != null && orderIds.Contains(t.OrderId) && t.Status == TicketStatus.Open)
            .Select(t => t.OrderId!)
            .Distinct()
            .ToListAsync(ct))
        .ToHashSet(StringComparer.Ordinal);
}
