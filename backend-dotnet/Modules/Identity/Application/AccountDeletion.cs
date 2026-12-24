using System.Security.Cryptography;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Identity.Domain;
using TailorFit.Modules.Notification.Contracts;

namespace TailorFit.Modules.Identity.Application;

/// <summary>
/// How account deletion is timed (T41b). <see cref="CoolingOff"/> is how long a request waits before the account is
/// erased (ACCOUNT_DELETION_COOLING_OFF_DAYS, 14 by default), so a mistake or someone else using the phone can be undone.
/// <see cref="RetainedFor"/> is how long identity checks, guarantors and payout accounts are kept after deletion
/// (2 years, Precious's decision on KYC and guarantor records).
/// </summary>
public sealed record AccountDeletionOptions(TimeSpan CoolingOff, TimeSpan RetainedFor)
{
    public const string ConfirmationWord = "DELETE";
    public static readonly TimeSpan DefaultRetainedFor = TimeSpan.FromDays(730);
}

/// <summary>Identity's own records about a user that go when the account is erased.</summary>
public interface IAccountDeletionStore
{
    /// <summary>Accounts whose cooling-off period has ended and that are not erased yet, oldest first.</summary>
    Task<IReadOnlyList<User>> ListDueForErasureAsync(DateTimeOffset now, int limit, CancellationToken ct = default);

    /// <summary>Erased accounts whose retained records are due to be purged, oldest first.</summary>
    Task<IReadOnlyList<User>> ListDueForRetainedPurgeAsync(DateTimeOffset deletedBefore, int limit, CancellationToken ct = default);

    /// <summary>
    /// Deletes sessions, reset tokens, sign-in codes, wrong-password counts, known devices and security events, and withdraws every consent
    /// still held. Consent records stay as proof of what was agreed and when.
    /// </summary>
    Task DeleteSignInDataAsync(string userId, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>Collects what each module needs finished before the account can go.</summary>
public sealed class AccountDeletionBlockers(IEnumerable<IAccountErasure> erasures)
{
    public async Task<IReadOnlyList<AccountDeletionBlocker>> ListAsync(User user, CancellationToken ct = default)
    {
        var blockers = new List<AccountDeletionBlocker>();
        foreach (var erasure in erasures)
            blockers.AddRange(await erasure.BlockersAsync(user.Id, user.Role, ct));
        return blockers;
    }
}

public sealed class GetAccountDeletionStatus(IUserRepository users, AccountDeletionBlockers blockers, AccountDeletionOptions options)
{
    public async Task<Result<AccountDeletionStatusResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null || user.IsDeleted) return Error.NotFound();
        return await AccountDeletionMapper.ToResponseAsync(user, blockers, options, ct);
    }
}

/// <summary>
/// The user asks to delete their own account. They must type their password and the word DELETE. Nothing may block it
/// (an order in progress, money still moving, an open dispute). The account is erased after the cooling-off period
/// unless they cancel; they are told by email and push, and the request shows in their sign-in history.
/// </summary>
public sealed class RequestAccountDeletion(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    PasswordAttempts attempts,
    AccountDeletionBlockers blockers,
    ISecurityEventRepository events,
    INotificationPublisher notifications,
    AccountDeletionOptions options,
    TimeProvider clock)
{
    public async Task<Result<AccountDeletionStatusResponse>> HandleAsync(
        string userId, RequestAccountDeletionRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null || user.IsDeleted) return Error.NotFound();
        if (user.Role == Roles.Admin) return Error.Forbidden("Admin accounts can't be deleted from the app.");

        if (!string.Equals(request.Confirmation?.Trim(), AccountDeletionOptions.ConfirmationWord, StringComparison.OrdinalIgnoreCase))
            return Error.Validation($"Type {AccountDeletionOptions.ConfirmationWord} to confirm.");

        var attempt = await attempts.BeginAsync(user, origin, ct);
        if (attempt.Refusal is not null) return attempt.Refusal;
        if (string.IsNullOrEmpty(request.Password) || !passwordHasher.Verify(user, request.Password))
            return Error.Validation("That password isn't right.");
        await attempts.SucceededAsync(attempt, ct);

        if (user.IsDeletionPending)
            return await AccountDeletionMapper.ToResponseAsync(user, blockers, options, ct);

        var blocking = await blockers.ListAsync(user, ct);
        if (blocking.Count > 0)
            return Error.Conflict("You can't delete your account yet. " + string.Join(" ", blocking.Select(b => b.Message)));

        var now = clock.GetUtcNow();
        user.RequestDeletion(now, options.CoolingOff);
        events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.DeletionRequested, origin, null, now));
        await users.SaveChangesAsync(ct);

        await notifications.NotifyUserAsync(user.Id, user.Role,
            "Your TailorFit account will be deleted",
            $"We'll delete your TailorFit account and personal data on {user.DeletionScheduledForUtc:d MMMM yyyy}. " +
            "To keep your account, open Profile > Privacy & data and cancel before then. " +
            "If you didn't ask for this, cancel it and change your password.",
            sendEmail: true, ct);

        return await AccountDeletionMapper.ToResponseAsync(user, blocking, options);
    }
}

public sealed class CancelAccountDeletion(
    IUserRepository users,
    ISecurityEventRepository events,
    INotificationPublisher notifications,
    TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, ClientOrigin origin, CancellationToken ct = default)
    {
        var user = await users.FindByIdAsync(userId, ct);
        if (user is null || user.IsDeleted) return Error.NotFound();
        if (!user.IsDeletionPending) return true;

        user.CancelDeletion();
        events.Add(SecurityEvent.Record(user.Id, SecurityEventTypes.DeletionCancelled, origin, null, clock.GetUtcNow()));
        await users.SaveChangesAsync(ct);

        await notifications.NotifyUserAsync(user.Id, user.Role,
            "Your TailorFit account is staying",
            "You cancelled the deletion of your TailorFit account, so nothing will be deleted.",
            sendEmail: true, ct);
        return true;
    }
}

/// <summary>
/// Runs daily. Erases each account whose cooling-off period has ended, unless something blocks it again (for example an
/// order placed during the cooling-off period); such an account waits and is retried on the next run. Then purges what
/// was kept for <see cref="AccountDeletionOptions.RetainedFor"/> after deletion. A failure leaves the account due, and
/// every step is safe to repeat, so the next run finishes it.
/// </summary>
public sealed class AccountDeletionSweep(
    IAccountDeletionStore store,
    IUserRepository users,
    IPasswordHasher passwordHasher,
    AccountDeletionBlockers blockers,
    IEnumerable<IAccountErasure> erasures,
    ITransactionalEmail email,
    IObjectStorage storage,
    AccountDeletionOptions options,
    ILogger<AccountDeletionSweep> logger)
{
    private const int BatchSize = 50;

    public sealed record Outcome(int Erased, int Waiting, int Failed, int Purged);

    public async Task<Outcome> RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        int erased = 0, waiting = 0, failed = 0, purged = 0;

        foreach (var user in await store.ListDueForErasureAsync(now, BatchSize, ct))
        {
            try
            {
                var blocking = await blockers.ListAsync(user, ct);
                if (blocking.Count > 0)
                {
                    waiting++;
                    logger.LogInformation("Account {UserId} is due for deletion but waits for: {Blockers}.",
                        user.Id, string.Join(", ", blocking.Select(b => b.Code)));
                    continue;
                }

                var address = user.Email;
                var profilePhotoKey = user.ProfilePhotoObjectKey;
                foreach (var erasure in erasures)
                    await erasure.EraseAsync(user.Id, user.Role, now, ct);
                if (!string.IsNullOrWhiteSpace(profilePhotoKey) && storage.IsConfigured)
                {
                    try { await storage.DeleteObjectsAsync([profilePhotoKey], ct); }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "Couldn't delete profile photo for erased account {UserId}.", user.Id);
                    }
                }
                await store.DeleteSignInDataAsync(user.Id, now, ct);
                user.Erase(now, passwordHasher.Hash(user, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))));
                await users.SaveChangesAsync(ct);
                erased++;

                await SendDeletedEmailAsync(address, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger.LogError(ex, "Deleting account {UserId} failed; will retry next run.", user.Id);
            }
        }

        foreach (var user in await store.ListDueForRetainedPurgeAsync(now - options.RetainedFor, BatchSize, ct))
        {
            try
            {
                foreach (var erasure in erasures)
                    await erasure.PurgeRetainedAsync(user.Id, user.Role, now, ct);
                user.MarkRetainedRecordsPurged(now);
                await users.SaveChangesAsync(ct);
                purged++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failed++;
                logger.LogError(ex, "Purging retained records of deleted account {UserId} failed; will retry next run.", user.Id);
            }
        }

        if (erased + waiting + failed + purged > 0)
            logger.LogInformation(
                "Account deletion sweep: {Erased} erased, {Waiting} waiting on blockers, {Failed} failed, {Purged} retained records purged.",
                erased, waiting, failed, purged);
        return new Outcome(erased, waiting, failed, purged);
    }

    private async Task SendDeletedEmailAsync(string address, CancellationToken ct)
    {
        if (!email.IsConfigured) return;
        try
        {
            await email.SendAsync(address, "Your TailorFit account has been deleted",
                "We've deleted your TailorFit account and the personal data linked to it, as you asked. " +
                "We keep order, payment and dispute records for as long as the law requires, without your name or contact " +
                "details where we can. You can sign up again with this email address at any time.", ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The account is already erased; a lost goodbye email must not make the sweep retry it.
            logger.LogWarning(ex, "Couldn't send the account-deleted email.");
        }
    }
}

internal static class AccountDeletionMapper
{
    public static async Task<AccountDeletionStatusResponse> ToResponseAsync(
        User user, AccountDeletionBlockers blockers, AccountDeletionOptions options, CancellationToken ct) =>
        await ToResponseAsync(user, await blockers.ListAsync(user, ct), options);

    public static Task<AccountDeletionStatusResponse> ToResponseAsync(
        User user, IReadOnlyList<AccountDeletionBlocker> blocking, AccountDeletionOptions options) =>
        Task.FromResult(new AccountDeletionStatusResponse(
            user.IsDeletionPending ? AccountDeletionStatuses.Scheduled : AccountDeletionStatuses.None,
            user.IsDeletionPending ? user.DeletionRequestedAtUtc : null,
            user.DeletionScheduledForUtc,
            (int)options.CoolingOff.TotalDays,
            blocking));
}
