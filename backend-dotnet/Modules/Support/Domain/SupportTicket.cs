namespace TailorFit.Modules.Support.Domain;

public sealed class SupportTicket
{
    public const int MaxSubjectLength = 200;
    public const int MaxDescriptionLength = 4000;
    public const int MaxOrderIdLength = 64;
    public const int MaxResolutionNoteLength = 2000;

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

    /// <summary>When an admin resolved it; null while open and for tickets resolved before T26.</summary>
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    /// <summary>The admin who resolved it; null while open and for tickets resolved before T26.</summary>
    public string? ResolvedByUserId { get; private set; }

    public static SupportTicket Open(string userId, string role, string? orderId, string subject, string description) =>
        new() { UserId = userId, Role = role, OrderId = orderId, Subject = subject, Description = description };

    /// <summary>Resolves the ticket and returns null, or returns why not and changes nothing.</summary>
    public TicketRefusal? Resolve(string? action, string? note, string adminUserId, DateTimeOffset now)
    {
        if (Status == TicketStatus.Resolved) return new(TicketRefusalKind.AlreadyResolved, "This ticket is already resolved.");

        var matchedAction = TicketActions.Match(action);
        var trimmedNote = note?.Trim();
        if (matchedAction is null)
            return new(TicketRefusalKind.Invalid, $"action must be one of {string.Join(", ", TicketActions.All)}.");
        if (string.IsNullOrEmpty(trimmedNote)) return new(TicketRefusalKind.Invalid, "Write a note for the person who raised the ticket.");
        if (trimmedNote.Length > MaxResolutionNoteLength)
            return new(TicketRefusalKind.Invalid, $"The note is too long (max {MaxResolutionNoteLength} characters).");

        Status = TicketStatus.Resolved;
        ResolutionNote = $"{matchedAction}: {trimmedNote}";
        ResolvedAtUtc = now;
        ResolvedByUserId = adminUserId;
        return null;
    }

    /// <summary>Reopens a resolved ticket, preserving the previous resolution and new reason in the ticket history.</summary>
    public TicketRefusal? Reopen(string? reason, DateTimeOffset now)
    {
        if (Status != TicketStatus.Resolved)
            return new(TicketRefusalKind.AlreadyOpen, "This ticket is already open.");

        var trimmedReason = reason?.Trim();
        if (string.IsNullOrEmpty(trimmedReason))
            return new(TicketRefusalKind.Invalid, "Explain why you are reopening this ticket.");
        if (trimmedReason.Length > 1000)
            return new(TicketRefusalKind.Invalid, "Reopen reason is too long (max 1000 characters).");

        var historyParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(ResolutionNote))
        {
            var resolvedStamp = (ResolvedAtUtc ?? now).ToString("yyyy-MM-dd HH:mm 'UTC'");
            historyParts.Add($"[Resolved {resolvedStamp}] {ResolutionNote.Trim()}");
        }
        var reopenedStamp = now.ToString("yyyy-MM-dd HH:mm 'UTC'");
        historyParts.Add($"[Reopened {reopenedStamp}] {trimmedReason}");

        Description = AppendHistory(Description.Trim(), string.Join("\n\n", historyParts));
        Status = TicketStatus.Open;
        ResolutionNote = null;
        ResolvedAtUtc = null;
        ResolvedByUserId = null;
        return null;
    }

    /// <summary>Adds the newest history. When it doesn't fit, the start (the original complaint) is kept and later text is cut.</summary>
    private static string AppendHistory(string description, string newest)
    {
        const string separator = "\n\n";
        const string shortened = "\n[older history shortened]";
        if (description.Length + separator.Length + newest.Length <= MaxDescriptionLength)
            return description + separator + newest;

        var room = Math.Max(0, MaxDescriptionLength - newest.Length - separator.Length - shortened.Length);
        return description[..Math.Min(room, description.Length)] + shortened + separator + newest;
    }
}

public static class TicketStatus
{
    public const string Open = "Open";
    public const string Resolved = "Resolved";

    public static readonly IReadOnlyList<string> All = [Open, Resolved];

    /// <summary>The canonical spelling, or null when the value is not a status.</summary>
    public static string? Match(string? value) =>
        All.FirstOrDefault(s => s.Equals(value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>What support did to settle a ticket. The label is kept at the start of the resolution note.</summary>
public static class TicketActions
{
    public static readonly IReadOnlyList<string> All =
        ["ApproveFreeRemake", "IssueRefund", "ReleaseEscrow", "ReassignTailor", "ReassignRider", "UnlockScanQuota", "GeneralResolve"];

    /// <summary>The canonical spelling, or null when the value is not an action.</summary>
    public static string? Match(string? value) =>
        All.FirstOrDefault(a => a.Equals(value?.Trim(), StringComparison.OrdinalIgnoreCase));
}

public enum TicketRefusalKind
{
    Invalid,
    AlreadyResolved,
    AlreadyOpen
}

public sealed record TicketRefusal(TicketRefusalKind Kind, string Message);
