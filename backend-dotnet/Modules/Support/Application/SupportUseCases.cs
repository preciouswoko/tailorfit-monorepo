using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Support.Contracts;
using TailorFit.Modules.Support.Domain;

namespace TailorFit.Modules.Support.Application;

public interface ITicketRepository
{
    Task<IReadOnlyList<SupportTicket>> ListAsync(string? ownerUserId, string? role, int limit, CancellationToken ct = default);
    Task<SupportTicket?> FindAsync(string ticketId, CancellationToken ct = default);
    void Add(SupportTicket ticket);
    Task SaveChangesAsync(CancellationToken ct = default);
}

internal static class TicketMapping
{
    public static TicketResponse ToResponse(this SupportTicket t) =>
        new(t.Id, t.UserId, t.Role, t.OrderId, t.Subject, t.Description, t.Status, t.ResolutionNote, t.CreatedAtUtc);
}

public sealed class ListTickets(ITicketRepository tickets)
{
    public const int PageSize = 100;

    /// <summary>Admins see every ticket (optionally filtered by role); everyone else sees only their own.</summary>
    public async Task<IReadOnlyList<TicketResponse>> HandleAsync(string userId, bool isAdmin, string? roleFilter, CancellationToken ct = default)
    {
        var owner = isAdmin ? null : userId;
        var role = isAdmin && !string.IsNullOrWhiteSpace(roleFilter) ? roleFilter : null;
        var items = await tickets.ListAsync(owner, role, PageSize, ct);
        return items.Select(t => t.ToResponse()).ToList();
    }
}

public sealed class OpenTicket(ITicketRepository tickets, INotificationPublisher notifications)
{
    public async Task<TicketResponse> HandleAsync(string userId, string userRole, CreateTicketRequest request, CancellationToken ct = default)
    {
        var ticket = SupportTicket.Open(userId, userRole, request.OrderId, request.Subject, request.Description);
        tickets.Add(ticket);
        await tickets.SaveChangesAsync(ct);

        await notifications.NotifyRoleAsync("Admin", $"New {userRole} Ticket ({ticket.Id})", request.Subject, ct: ct);
        return ticket.ToResponse();
    }
}

public sealed class ResolveTicket(ITicketRepository tickets, INotificationPublisher notifications)
{
    public async Task<Result<TicketResponse>> HandleAsync(string ticketId, ResolveTicketRequest request, CancellationToken ct = default)
    {
        var ticket = await tickets.FindAsync(ticketId, ct);
        if (ticket is null) return Error.NotFound();

        ticket.Resolve(request.Action, request.ResolutionNote);
        await tickets.SaveChangesAsync(ct);

        await notifications.NotifyUserAsync(
            ticket.UserId, ticket.Role, $"Support Ticket {ticket.Id} Resolved", ticket.ResolutionNote!, sendEmail: true, ct);
        return ticket.ToResponse();
    }
}
