namespace TailorFit.Modules.Support.Contracts;

public record CreateTicketRequest(string? OrderId, string Subject, string Description);
public record ResolveTicketRequest(string? Action, string? ResolutionNote);
public record ReopenTicketRequest(string? Reason);

public record TicketResponse(
    string Id,
    string UserId,
    string Role,
    string? OrderId,
    string Subject,
    string Description,
    string Status,
    string? ResolutionNote,
    DateTimeOffset CreatedAtUtc);

/// <summary>Who raised a ticket, with the details support needs to reach them.</summary>
public record TicketRequester(string UserId, string Role, string? FullName, string? Email, string? PhoneNumber);

/// <summary>A ticket on the admin support desk (T26), with its requester and who resolved it.</summary>
public record AdminTicketResponse(
    string Id,
    TicketRequester Requester,
    string? OrderId,
    string Subject,
    string Description,
    string Status,
    string? ResolutionNote,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ResolvedAtUtc,
    string? ResolvedByUserId);
