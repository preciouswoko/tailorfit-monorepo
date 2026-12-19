namespace TailorFit.Modules.Identity.Contracts;

/// <summary>
/// Asks to delete the caller's own account. <see cref="Password"/> re-confirms who they are and
/// <see cref="Confirmation"/> must be the word DELETE, so a stolen phone with an open session can't do it by accident.
/// </summary>
public record RequestAccountDeletionRequest(string? Password, string? Confirmation);

/// <summary>Something that must be finished before an account can be deleted, such as an order still in progress.</summary>
public record AccountDeletionBlocker(string Code, string Message);

/// <summary>
/// Where the caller's deletion stands. <see cref="Status"/> is None or Scheduled. <see cref="Blockers"/> lists what must
/// be finished first; a scheduled deletion waits for them too.
/// </summary>
public record AccountDeletionStatusResponse(
    string Status,
    DateTimeOffset? RequestedAtUtc,
    DateTimeOffset? ScheduledForUtc,
    int CoolingOffDays,
    IReadOnlyList<AccountDeletionBlocker> Blockers);

public static class AccountDeletionStatuses
{
    public const string None = "None";
    public const string Scheduled = "Scheduled";
}

/// <summary>
/// One module's part in deleting an account (T41b). Identity calls every implementation: first
/// <see cref="BlockersAsync"/> when the user asks and again before erasing, then <see cref="EraseAsync"/> when the
/// cooling-off period ends, and <see cref="PurgeRetainedAsync"/> once the records kept after deletion reach the end of
/// their retention period. Every method must be safe to run again, because a later module can fail and the sweep then
/// retries the whole account on its next run.
/// </summary>
public interface IAccountErasure
{
    /// <summary>What this module needs finished first, in words the user can act on. Empty when nothing blocks.</summary>
    Task<IReadOnlyList<AccountDeletionBlocker>> BlockersAsync(string userId, string role, CancellationToken ct = default);

    /// <summary>
    /// Deletes or anonymises this module's personal data about the user. Records TailorFit must keep (money, orders,
    /// disputes, identity checks) stay, with personal details removed where the record still works without them.
    /// </summary>
    Task EraseAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Deletes what <see cref="EraseAsync"/> kept for the retention period (2 years after deletion).</summary>
    Task PurgeRetainedAsync(string userId, string role, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>Codes for <see cref="AccountDeletionBlocker.Code"/>, so the app can link each to the right screen.</summary>
public static class AccountDeletionBlockerCodes
{
    public const string OpenOrders = "OpenOrders";
    public const string ActiveTrips = "ActiveTrips";
    public const string UnpaidInvoices = "UnpaidInvoices";
    public const string PayoutsInProgress = "PayoutsInProgress";
    public const string PremiumRenewing = "PremiumRenewing";
    public const string OpenSupportTickets = "OpenSupportTickets";
}
