using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Support.Contracts;
using TailorFit.Modules.Support.Domain;

namespace TailorFit.Modules.Support.Application;

/// <summary>
/// The admin support desk's filters. <paramref name="Term"/> matches part of the ticket id, subject or description;
/// <paramref name="RequesterUserIds"/> matches tickets raised by these users. When both are given a ticket matches either.
/// </summary>
public sealed record TicketQuery(
    string? Status, string? Role, string? OrderId, string? Term, IReadOnlyCollection<string>? RequesterUserIds, PageRequest Page);

public interface ITicketRepository
{
    Task<IReadOnlyList<SupportTicket>> ListAsync(string? ownerUserId, string? role, int limit, CancellationToken ct = default);

    /// <summary>Tickets matching the desk's filters, open ones first and then newest first, untracked.</summary>
    Task<(IReadOnlyList<SupportTicket> Items, int Total)> SearchAsync(TicketQuery query, CancellationToken ct = default);

    Task<SupportTicket?> FindAsync(string ticketId, CancellationToken ct = default);
    void Add(SupportTicket ticket);
    Task SaveChangesAsync(CancellationToken ct = default);
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

internal static class TicketMapping
{
    public static TicketResponse ToResponse(this SupportTicket t) =>
        new(t.Id, t.UserId, t.Role, t.OrderId, t.Subject, t.Description, t.Status, t.ResolutionNote, t.CreatedAtUtc);

    public static AdminTicketResponse ToAdmin(this SupportTicket t, UserContact? requester) =>
        new(t.Id, new TicketRequester(t.UserId, t.Role, requester?.FullName, requester?.Email, requester?.PhoneNumber),
            t.OrderId, t.Subject, t.Description, t.Status, t.ResolutionNote, t.CreatedAtUtc, t.ResolvedAtUtc, t.ResolvedByUserId);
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

/// <summary>
/// The admin support desk (T26): tickets from customers, tailors and riders in one queue, filtered by status, role or
/// order, and searched by ticket id, subject, description or the requester's name, email or phone.
/// </summary>
public sealed class SearchTickets(ITicketRepository tickets, IUserDirectory users)
{
    public const int MaxSearchLength = 100;
    public const int MaxPeopleMatched = 50;
    private static readonly string[] Roles = ["Customer", "Tailor", "Rider", "Admin"];

    public async Task<Result<PagedResponse<AdminTicketResponse>>> HandleAsync(
        string? status, string? role, string? orderId, string? search, PageRequest page, CancellationToken ct = default)
    {
        string? statusFilter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            statusFilter = TicketStatus.Match(status);
            if (statusFilter is null) return Error.Validation($"status must be one of {string.Join(", ", TicketStatus.All)}.");
        }

        string? roleFilter = null;
        if (!string.IsNullOrWhiteSpace(role))
        {
            roleFilter = Roles.FirstOrDefault(r => r.Equals(role.Trim(), StringComparison.OrdinalIgnoreCase));
            if (roleFilter is null) return Error.Validation($"role must be one of {string.Join(", ", Roles)}.");
        }

        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        if (term?.Length > MaxSearchLength) return Error.Validation($"search is too long (max {MaxSearchLength} characters).");
        IReadOnlyCollection<string>? people = null;
        if (term is not null)
            people = [term, .. await users.SearchUserIdsAsync(term, MaxPeopleMatched, ct)];

        var order = string.IsNullOrWhiteSpace(orderId) ? null : orderId.Trim();
        var (items, total) = await tickets.SearchAsync(new TicketQuery(statusFilter, roleFilter, order, term, people, page), ct);

        var contacts = (await users.GetContactsAsync(items.Select(t => t.UserId).Distinct().ToList(), ct)).ToDictionary(c => c.UserId);
        return new PagedResponse<AdminTicketResponse>(
            items.Select(t => t.ToAdmin(contacts.GetValueOrDefault(t.UserId))).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>One ticket on the admin support desk, with the requester's contact details.</summary>
public sealed class GetAdminTicket(ITicketRepository tickets, IUserDirectory users)
{
    public async Task<Result<AdminTicketResponse>> HandleAsync(string ticketId, CancellationToken ct = default)
    {
        var ticket = await tickets.FindAsync(ticketId, ct);
        if (ticket is null) return Error.NotFound();
        return ticket.ToAdmin(await users.GetContactAsync(ticket.UserId, ct));
    }
}

public sealed class OpenTicket(ITicketRepository tickets, INotificationPublisher notifications)
{
    public async Task<Result<TicketResponse>> HandleAsync(string userId, string userRole, CreateTicketRequest request, CancellationToken ct = default)
    {
        var subject = request.Subject?.Trim() ?? string.Empty;
        var description = request.Description?.Trim() ?? string.Empty;
        var orderId = string.IsNullOrWhiteSpace(request.OrderId) ? null : request.OrderId.Trim();

        if (subject.Length is 0 or > SupportTicket.MaxSubjectLength)
            return Error.Validation($"subject is required and at most {SupportTicket.MaxSubjectLength} characters.");
        if (description.Length is 0 or > SupportTicket.MaxDescriptionLength)
            return Error.Validation($"description is required and at most {SupportTicket.MaxDescriptionLength} characters.");
        if (orderId is { Length: > SupportTicket.MaxOrderIdLength })
            return Error.Validation($"orderId is too long (max {SupportTicket.MaxOrderIdLength} characters).");

        var ticket = SupportTicket.Open(userId, userRole, orderId, subject, description);
        tickets.Add(ticket);
        await tickets.SaveChangesAsync(ct);

        await notifications.NotifyRoleAsync("Admin", $"New {userRole} Ticket ({ticket.Id})", subject,
            link: new NotificationLink(ticket.OrderId), ct: ct);
        return ticket.ToResponse();
    }
}

/// <summary>
/// An admin resolves a ticket with what was done and a note for the requester, who is told in-app and by email. A
/// ticket is resolved once (a second try is 409), and every resolution is audit-logged (T26).
/// </summary>
public sealed class ResolveTicket(ITicketRepository tickets, INotificationPublisher notifications, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<TicketResponse>> HandleAsync(
        string adminUserId, string ticketId, ResolveTicketRequest request, CancellationToken ct = default)
    {
        var ticket = await tickets.FindAsync(ticketId, ct);
        if (ticket is null) return Error.NotFound();

        var refusal = ticket.Resolve(request.Action, request.ResolutionNote, adminUserId, clock.GetUtcNow());
        if (refusal is not null)
            return refusal.Kind == TicketRefusalKind.AlreadyResolved ? Error.Conflict(refusal.Message) : Error.Validation(refusal.Message);
        if (!await tickets.TrySaveChangesAsync(ct))
            return Error.Conflict("This ticket was changed by another request. Reload and try again.");

        await audit.RecordAsync(
            adminUserId, AuditActions.SupportTicketResolved, AuditSubjectTypes.SupportTicket, ticket.Id, ticket.ResolutionNote, ct);
        await notifications.NotifyUserAsync(
            ticket.UserId, ticket.Role, $"Support Ticket {ticket.Id} Resolved", ticket.ResolutionNote!, sendEmail: true, ct);
        return ticket.ToResponse();
    }
}

/// <summary>Allows the requester (or an admin) to reopen a resolved ticket/dispute with a follow-up reason.</summary>
public sealed class ReopenTicket(
    ITicketRepository tickets, INotificationPublisher notifications, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<TicketResponse>> HandleAsync(
        string userId, bool isAdmin, string ticketId, ReopenTicketRequest request, CancellationToken ct = default)
    {
        var ticket = await tickets.FindAsync(ticketId, ct);
        if (ticket is null) return Error.NotFound();
        if (!isAdmin && !string.Equals(ticket.UserId, userId, StringComparison.Ordinal))
            return Error.Forbidden();

        var refusal = ticket.Reopen(request.Reason, clock.GetUtcNow());
        if (refusal is not null)
            return refusal.Kind == TicketRefusalKind.AlreadyOpen ? Error.Conflict(refusal.Message) : Error.Validation(refusal.Message);
        if (!await tickets.TrySaveChangesAsync(ct))
            return Error.Conflict("This ticket was changed by another request. Reload and try again.");

        if (isAdmin)
            await audit.RecordAsync(
                userId, AuditActions.SupportTicketReopened, AuditSubjectTypes.SupportTicket, ticket.Id, request.Reason?.Trim(), ct);
        await notifications.NotifyRoleAsync(
            "Admin", $"Support Ticket Reopened ({ticket.Id})", request.Reason?.Trim() ?? ticket.Subject,
            link: new NotificationLink(ticket.OrderId), ct: ct);
        return ticket.ToResponse();
    }
}

/// <summary>Tickets opened by another module for a user (T29 claims). Admins are told like for any new ticket.</summary>
public sealed class SupportDesk(ITicketRepository tickets, INotificationPublisher notifications) : ISupportDesk
{
    public async Task<string> OpenAsync(
        string userId, string role, string? orderId, string subject, string description, CancellationToken ct = default)
    {
        var ticket = SupportTicket.Open(
            userId, role, orderId, Cut(subject.Trim(), SupportTicket.MaxSubjectLength), Cut(description.Trim(), SupportTicket.MaxDescriptionLength));
        tickets.Add(ticket);
        await tickets.SaveChangesAsync(ct);
        await notifications.NotifyRoleAsync("Admin", $"New {role} Ticket ({ticket.Id})", ticket.Subject,
            link: new NotificationLink(ticket.OrderId), ct: ct);
        return ticket.Id;
    }

    private static string Cut(string text, int max) => text.Length > max ? text[..max] : text;
}
