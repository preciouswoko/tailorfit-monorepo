namespace TailorFit.Modules.Support.Contracts;

public record CreateTicketRequest(string? OrderId, string Subject, string Description);
public record ResolveTicketRequest(string Action, string ResolutionNote);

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
