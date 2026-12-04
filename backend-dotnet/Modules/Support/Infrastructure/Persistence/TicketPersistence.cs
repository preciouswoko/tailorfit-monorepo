using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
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

    public Task<SupportTicket?> FindAsync(string ticketId, CancellationToken ct = default) =>
        Tickets.FirstOrDefaultAsync(t => t.Id == ticketId, ct);

    public void Add(SupportTicket ticket) => Tickets.Add(ticket);

    public Task SaveChangesAsync(CancellationToken ct = default) => db.SaveChangesAsync(ct);
}
