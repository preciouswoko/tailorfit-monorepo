namespace TailorFit.Modules.Support.Domain;

public sealed class SupportTicket
{
    private SupportTicket() { }

    public string Id { get; private set; } = $"TKT-{Guid.NewGuid():N}"[..16].ToUpperInvariant();
    public string UserId { get; private set; } = string.Empty;
    public string Role { get; private set; } = "Customer";
    public string? OrderId { get; private set; }
    public string Subject { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public string Status { get; private set; } = TicketStatus.Open;
    public string? ResolutionNote { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; } = DateTimeOffset.UtcNow;

    public static SupportTicket Open(string userId, string role, string? orderId, string subject, string description) =>
        new() { UserId = userId, Role = role, OrderId = orderId, Subject = subject, Description = description };

    public void Resolve(string action, string note)
    {
        Status = TicketStatus.Resolved;
        ResolutionNote = $"{action}: {note}";
    }
}

public static class TicketStatus
{
    public const string Open = "Open";
    public const string Resolved = "Resolved";
}
