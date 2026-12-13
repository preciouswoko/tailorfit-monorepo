namespace TailorFit.Modules.Support.Contracts;

/// <summary>Lets other modules open a ticket on someone's behalf, such as a lost or damaged item claim (T29).</summary>
public interface ISupportDesk
{
    /// <summary>Opens a ticket for this user and tells the admins. Returns the ticket id. Long text is cut to fit.</summary>
    Task<string> OpenAsync(string userId, string role, string? orderId, string subject, string description, CancellationToken ct = default);
}
