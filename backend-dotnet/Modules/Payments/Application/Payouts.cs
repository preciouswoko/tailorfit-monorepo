using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

internal static class PayoutMapper
{
    public static PayoutResponse ToResponse(Payout p) => new(
        p.Id, p.UserId, p.PayeeRole.ToString(), p.OrderId, p.TripId, p.AmountMinor, p.Currency, p.Status.ToString(), p.BlockedReason,
        p.HoldReason, p.FailureReason, p.Attempts, p.CreatedAtUtc, p.SentAtUtc, p.PaidAtUtc, p.Purpose.ToString());

    public static RefundResponse ToResponse(Refund r) => new(
        r.Id, r.OrderId, r.PaymentReference, r.Kind.ToString(), r.AmountMinor, r.TaxMinor, r.Currency, r.Status.ToString(), r.Reason,
        r.FailureReason, r.CreatedAtUtc, r.ProcessedAtUtc);

    public static PayoutAccountResponse ToResponse(PayoutAccount a, PayoutOptions options) => new(
        a.BankCode, a.BankName, a.MaskedAccountNumber, a.AccountName, a.Currency, a.VerifiedAtUtc, a.PayableFrom(options.NewAccountHold));

    public static PayoutFreezeResponse ToResponse(PayoutControl c) => new(c.IsFrozen, c.Reason, c.ChangedByUserId, c.ChangedAtUtc);

    public static TailorAdvanceResponse ToAdvanceResponse(PayoutControl c) =>
        new(c.TailorAdvanceBps / 100, c.TailorAdvanceChangedByUserId, c.TailorAdvanceChangedAtUtc);

    public static bool TryParse<T>(string? value, out T? result) where T : struct, Enum
    {
        result = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        var name = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value.Trim(), StringComparison.OrdinalIgnoreCase));
        if (name is null) return false;
        result = Enum.Parse<T>(name);
        return true;
    }

    /// <summary>A required reason for an admin action, trimmed, or the validation error.</summary>
    public static (string? Reason, Error? Error) Reason(string? value, int max)
    {
        var reason = value?.Trim();
        if (string.IsNullOrEmpty(reason)) return (null, Error.Validation("Give a reason."));
        return reason.Length > max ? (null, Error.Validation($"reason is too long (max {max} characters).")) : (reason, null);
    }
}

/// <summary>Banks a payee can choose for their payout account.</summary>
public sealed class ListPayoutBanks(IPayoutProvider provider)
{
    public const string Currency = "NGN";

    public async Task<Result<IReadOnlyList<BankResponse>>> HandleAsync(CancellationToken ct = default)
    {
        if (!provider.IsConfigured) return Error.Unavailable("Payouts are not available right now.");
        var banks = await provider.ListBanksAsync(Currency, ct);
        if (banks is null) return Error.UpstreamFailure("Couldn't load the list of banks. Try again.");
        return banks.Select(b => new BankResponse(b.Code, b.Name)).OrderBy(b => b.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}

public sealed class GetMyPayoutAccount(IPayoutRepository payouts, PayoutOptions options)
{
    public async Task<Result<PayoutAccountResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var account = await payouts.FindAccountAsync(userId, ct);
        return account is null ? Error.NotFound("Add a bank account to get paid.") : PayoutMapper.ToResponse(account, options);
    }
}

/// <summary>
/// A tailor or rider sets the bank account their payouts go to. The bank must confirm the account exists (its holder's
/// name is stored and shown), the account must not be blacklisted, and the provider must accept it as a transfer
/// recipient. Every change is geo-tagged, emailed to the user, and starts a cooling-off period before payouts go there.
/// </summary>
public sealed partial class SetMyPayoutAccount(
    IPayoutRepository payouts,
    IPayoutProvider provider,
    IBlacklist blacklist,
    ISecurityEvents securityEvents,
    INotificationPublisher notifications,
    PayoutOptions options,
    TimeProvider clock)
{
    public async Task<Result<PayoutAccountResponse>> HandleAsync(
        string userId, string role, SetPayoutAccountRequest request, ClientOrigin origin, CancellationToken ct = default)
    {
        var bankCode = request.BankCode?.Trim() ?? string.Empty;
        var accountNumber = request.AccountNumber?.Trim() ?? string.Empty;
        if (!BankCodePattern().IsMatch(bankCode)) return Error.Validation("Choose your bank.");
        if (!NubanPattern().IsMatch(accountNumber)) return Error.Validation("accountNumber must be your 10-digit account number.");
        if (!provider.IsConfigured) return Error.Unavailable("Payouts are not available right now.");

        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(BankAccount: accountNumber), ct))
            return Error.Forbidden("This bank account can't be used. Contact support.");

        var banks = await provider.ListBanksAsync(ListPayoutBanks.Currency, ct);
        if (banks is null) return Error.UpstreamFailure("Couldn't reach the bank. Try again.");
        var bank = banks.FirstOrDefault(b => b.Code == bankCode);
        if (bank is null) return Error.Validation("Choose your bank from the list.");

        var lookup = await provider.ResolveAccountAsync(accountNumber, bankCode, ct);
        if (lookup.Outcome == ProviderOutcome.Unreachable) return Error.UpstreamFailure("Couldn't reach the bank. Try again.");
        if (lookup is not { Outcome: ProviderOutcome.Succeeded, AccountName: { Length: > 0 } name })
            return Error.Validation("The bank couldn't find this account. Check the number and bank.");

        var recipient = await provider.CreateRecipientAsync(name, accountNumber, bankCode, ListPayoutBanks.Currency, ct);
        if (recipient is null) return Error.UpstreamFailure("Couldn't register this account for payouts. Try again.");

        var now = clock.GetUtcNow();
        var account = await payouts.FindAccountAsync(userId, ct);
        if (account is null)
        {
            account = PayoutAccount.Verified(userId, bankCode, bank.Name, accountNumber, name, recipient, ListPayoutBanks.Currency, now);
            payouts.Add(account);
        }
        else
        {
            account.Replace(bankCode, bank.Name, accountNumber, name, recipient, ListPayoutBanks.Currency, now);
        }
        if (!await payouts.TrySaveChangesAsync(ct)) return Error.Conflict("Try again.");

        await securityEvents.RecordAsync(userId, SecurityEventNames.PayoutAccountChanged, origin, $"{bank.Name} {account.MaskedAccountNumber}", ct);
        await notifications.NotifyUserAsync(userId, role, "Payout bank account changed",
            $"Your payouts will go to {name}, {bank.Name} {account.MaskedAccountNumber}, from " +
            $"{account.PayableFrom(options.NewAccountHold):d MMM yyyy HH:mm} UTC. If this wasn't you, use \"This wasn't me\" and contact support now.",
            sendEmail: true, ct: ct);
        return PayoutMapper.ToResponse(account, options);
    }

    [GeneratedRegex("^[0-9A-Za-z]{3,10}$")]
    private static partial Regex BankCodePattern();

    [GeneratedRegex("^[0-9]{10}$")]
    private static partial Regex NubanPattern();
}

/// <summary>The signed-in tailor's or rider's payouts, newest first.</summary>
public sealed class ListMyPayouts(IPayoutRepository payouts)
{
    public async Task<Result<PagedResponse<PayoutResponse>>> HandleAsync(
        string userId, string? status, PageRequest page, CancellationToken ct = default)
    {
        if (!PayoutMapper.TryParse<PayoutStatus>(status, out var filter))
            return Error.Validation($"status must be one of {string.Join(", ", Enum.GetNames<PayoutStatus>())}.");
        var (items, total) = await payouts.SearchPayoutsAsync(userId, filter, page, ct);
        return new PagedResponse<PayoutResponse>(items.Select(PayoutMapper.ToResponse).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>
/// Sends queued payouts and follows sent ones to the end. A payout goes out only when payouts aren't frozen, the payee
/// is still verified and not dormant, their bank account is verified, past its cooling-off period and not blacklisted.
/// The ledger is posted before the provider is called, with a reference the provider deduplicates, so a crash between
/// the two never pays twice: the next run asks the provider what happened to that reference.
/// </summary>
public sealed class PayoutSender(
    IPayoutRepository payouts,
    IPayoutProvider provider,
    IAccountStatus accounts,
    ITailorDirectory tailors,
    IRiderDirectory riders,
    IBlacklist blacklist,
    IFabricReturns fabricReturns,
    INotificationPublisher notifications,
    PayoutOptions options,
    TimeProvider clock,
    ILogger<PayoutSender> logger,
    TailorFitMetrics? metrics = null)
{
    private const int BatchSize = 50;
    private static readonly TimeSpan CheckAfter = TimeSpan.FromMinutes(1);

    public async Task SendQueuedAsync(CancellationToken ct = default)
    {
        if (!provider.IsConfigured || (await payouts.GetControlAsync(ct)).IsFrozen) return;
        var now = clock.GetUtcNow();
        for (var skip = 0; ; skip += BatchSize)
        {
            var ids = await payouts.ListPayoutIdsAsync([PayoutStatus.Queued], now, BatchSize, skip, ct);
            if (ids.Count == 0) break;
            foreach (var id in ids)
            {
                var payout = await payouts.FindPayoutAsync(id, ct);
                if (payout is { Status: PayoutStatus.Queued })
                {
                    using var logScope = BeginPayoutScope(payout);
                    await TrySendAsync(payout, ct);
                }
            }
            if (ids.Count < BatchSize) break;
        }
    }

    /// <summary>Asks the provider about payouts handed over more than a minute ago and settles them.</summary>
    public async Task CheckOutstandingAsync(CancellationToken ct = default)
    {
        if (!provider.IsConfigured) return;
        var before = clock.GetUtcNow() - CheckAfter;
        for (var skip = 0; ; skip += BatchSize)
        {
            var ids = await payouts.ListPayoutIdsAsync([PayoutStatus.Sending, PayoutStatus.Sent], before, BatchSize, skip, ct);
            if (ids.Count == 0) break;
            foreach (var id in ids)
            {
                var payout = await payouts.FindPayoutAsync(id, ct);
                if (payout is not null)
                {
                    using var logScope = BeginPayoutScope(payout);
                    await CheckAsync(payout, ct);
                }
            }
            if (ids.Count < BatchSize) break;
        }
    }

    /// <summary>A transfer webhook arrived: check that payout with the provider (the webhook body is never trusted).</summary>
    public async Task CheckByReferenceAsync(string reference, CancellationToken ct = default)
    {
        var payout = await payouts.FindPayoutByReferenceAsync(reference, ct);
        if (payout is { Status: PayoutStatus.Sending or PayoutStatus.Sent or PayoutStatus.Paid }) await CheckAsync(payout, ct);
    }

    private async Task TrySendAsync(Payout payout, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var account = await payouts.FindAccountAsync(payout.UserId, ct);
        var blocked = await BlockedReasonAsync(payout, account, now, ct);
        if (blocked is not null || account is null)
        {
            if (blocked is not null && payout.Block(blocked, now) && await payouts.TrySaveChangesAsync(ct))
            {
                await notifications.NotifyUserAsync(payout.UserId, payout.PayeeRole.ToString(), "Payout waiting",
                    $"{Naira.Format(payout.AmountMinor)} is waiting for you: {blocked}", ct: ct);
            }
            return;
        }

        if (await blacklist.IsBlacklistedAsync(new BlacklistCheck(BankAccount: account.AccountNumber), ct))
        {
            if (payout.Hold("The bank account failed a compliance check.", now) is null && await payouts.TrySaveChangesAsync(ct))
            {
                await notifications.NotifyRoleAsync("Admin", "Payout held",
                    $"Payout {payout.Id} ({Naira.Format(payout.AmountMinor)}) is held: its bank account is blacklisted.",
                    link: new NotificationLink(payout.OrderId), ct: ct);
            }
            return;
        }

        payout.StartSending(account.Id, account.RecipientCode, now);
        payouts.Add(LedgerPostings.PayoutSent(payout, provider.Name, now));
        if (!await payouts.TrySaveChangesAsync(ct)) return; // Another run took it.

        await TransferAsync(payout, account.RecipientCode, ct);
    }

    private async Task<string?> BlockedReasonAsync(Payout payout, PayoutAccount? account, DateTimeOffset now, CancellationToken ct)
    {
        var verified = payout.PayeeRole == PayeeRole.Tailor
            ? (await tailors.FindByUserAsync(payout.UserId, ct))?.IsVerified ?? false
            : (await riders.FindByUserAsync(payout.UserId, ct))?.IsVerified ?? false;
        if (!verified) return "your account must be verified before we can pay you.";
        if (await accounts.IsDormantAsync(payout.UserId, ct)) return "sign in to TailorFit to unlock your payouts.";
        if (payout.PayeeRole == PayeeRole.Tailor && await fabricReturns.FindHeldBackOrderAsync(payout.UserId, ct) is { } heldBack)
            return $"give the customer's fabric for order {heldBack} to the rider first.";
        if (account is null) return "add your bank account in the app to get paid.";
        if (account.PayableFrom(options.NewAccountHold) > now)
            return $"your new bank account can receive payouts from {account.PayableFrom(options.NewAccountHold):d MMM yyyy HH:mm} UTC.";
        return null;
    }

    private async Task TransferAsync(Payout payout, string recipientCode, CancellationToken ct)
    {
        var result = await provider.TransferAsync(
            new ProviderTransferRequest(payout.Reference, recipientCode, payout.AmountMinor, payout.Currency, $"TailorFit payout {payout.Id}"), ct);
        await ApplyAsync(payout, result, ct);
    }

    private async Task CheckAsync(Payout payout, CancellationToken ct)
    {
        var result = await provider.VerifyTransferAsync(payout.Reference, ct);
        if (result.Outcome == ProviderOutcome.NotFound && payout.Status == PayoutStatus.Sending)
        {
            // Never initiate a brand-new transfer while payouts are frozen; wait until unfrozen.
            if ((await payouts.GetControlAsync(ct)).IsFrozen) return;
            // We posted the ledger but the provider never got the transfer: send it again with the same reference.
            await TransferAsync(payout, payout.RecipientCode!, ct);
            return;
        }
        await ApplyAsync(payout, result, ct);
    }

    private IDisposable? BeginPayoutScope(Payout payout)
    {
        var scope = new Dictionary<string, object> { ["payoutId"] = payout.Id };
        if (!string.IsNullOrWhiteSpace(payout.OrderId)) scope["orderId"] = payout.OrderId;
        if (!string.IsNullOrWhiteSpace(payout.TripId)) scope["tripId"] = payout.TripId;
        return logger.BeginScope(scope);
    }

    private async Task ApplyAsync(Payout payout, ProviderTransferResult result, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        switch (result.Outcome)
        {
            case ProviderOutcome.Succeeded:
                if (payout.MarkPaid(result.TransferCode, now) && await payouts.TrySaveChangesAsync(ct))
                {
                    metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.PayoutTransfer);
                    await notifications.NotifyUserAsync(payout.UserId, payout.PayeeRole.ToString(), "You've been paid",
                        $"{Naira.Format(payout.AmountMinor)} is on its way to your bank account (order {payout.OrderId}).", ct: ct);
                }
                break;
            case ProviderOutcome.Pending:
                payout.MarkSent(result.TransferCode, now);
                await payouts.TrySaveChangesAsync(ct);
                break;
            case ProviderOutcome.Failed:
            case ProviderOutcome.NotFound:
                var reason = result.Detail ?? "The transfer failed.";
                var allowFromPaid = result.Outcome == ProviderOutcome.Failed &&
                    reason.Contains("reversed", StringComparison.OrdinalIgnoreCase);
                if (!payout.MarkFailed(reason, now, allowFromPaid)) break;
                payouts.Add(LedgerPostings.PayoutReversed(payout, provider.Name, now));
                if (!await payouts.TrySaveChangesAsync(ct)) break;
                metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.PayoutTransfer);
                logger.LogWarning("Payout {PayoutId} failed: {Reason}", payout.Id, reason);
                await notifications.NotifyRoleAsync("Admin", "Payout failed",
                    $"Payout {payout.Id} ({Naira.Format(payout.AmountMinor)}) to a {payout.PayeeRole.ToString().ToLowerInvariant()} failed: {reason} " +
                    "Retry it from the payouts screen once the cause is fixed.", link: new NotificationLink(payout.OrderId), ct: ct);
                break;
            case ProviderOutcome.Unreachable:
                metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.PayoutTransfer);
                // Unknown: the next run asks the provider about this reference.
                break;
        }
    }
}

/// <summary>
/// Sends queued refunds and follows accepted ones. Refunds stop while payouts are frozen. The ledger is posted before
/// the provider is called; a refund whose outcome is unknown is never re-sent blindly (the provider has no reference to
/// deduplicate on), so admins are told to check it.
/// </summary>
public sealed class RefundSender(
    IPayoutRepository payouts,
    IPaymentProvider provider,
    INotificationPublisher notifications,
    TimeProvider clock,
    ILogger<RefundSender> logger,
    TailorFitMetrics? metrics = null)
{
    private const int BatchSize = 50;
    private static readonly TimeSpan CheckAfter = TimeSpan.FromMinutes(1);

    public async Task SendQueuedAsync(CancellationToken ct = default)
    {
        if (!provider.IsConfigured || (await payouts.GetControlAsync(ct)).IsFrozen) return;
        var now = clock.GetUtcNow();
        for (var skip = 0; ; skip += BatchSize)
        {
            var ids = await payouts.ListRefundIdsAsync([RefundStatus.Queued], now, BatchSize, skip, ct);
            if (ids.Count == 0) break;
            foreach (var id in ids)
            {
                var refund = await payouts.FindRefundAsync(id, ct);
                if (refund is { Status: RefundStatus.Queued })
                {
                    using var logScope = BeginRefundScope(refund);
                    await SendAsync(refund, ct);
                }
            }
            if (ids.Count < BatchSize) break;
        }
    }

    public async Task CheckOutstandingAsync(CancellationToken ct = default)
    {
        if (!provider.IsConfigured) return;
        var before = clock.GetUtcNow() - CheckAfter;
        for (var skip = 0; ; skip += BatchSize)
        {
            var ids = await payouts.ListRefundIdsAsync([RefundStatus.Pending], before, BatchSize, skip, ct);
            if (ids.Count == 0) break;
            foreach (var id in ids)
            {
                var refund = await payouts.FindRefundAsync(id, ct);
                if (refund is not null)
                {
                    using var logScope = BeginRefundScope(refund);
                    await CheckAsync(refund, ct);
                }
            }
            if (ids.Count < BatchSize) break;
        }
    }

    /// <summary>A refund webhook arrived for this payment: check its open refunds with the provider.</summary>
    public async Task CheckForPaymentAsync(string paymentReference, string? providerRefundId = null, CancellationToken ct = default)
    {
        var openIds = await payouts.ListOpenRefundIdsForPaymentAsync(paymentReference, ct);
        foreach (var id in openIds)
        {
            var refund = await payouts.FindRefundAsync(id, ct);
            if (refund is null) continue;
            if (refund.Status == RefundStatus.Sending && refund.ProviderRefundId is null && openIds.Count == 1 && !string.IsNullOrWhiteSpace(providerRefundId))
            {
                refund.AttachProviderRefundId(providerRefundId, clock.GetUtcNow());
                await payouts.TrySaveChangesAsync(ct);
            }
            await CheckAsync(refund, ct);
        }
    }

    private async Task SendAsync(Refund refund, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        refund.StartSending(now);
        payouts.Add(LedgerPostings.RefundSent(refund, provider.Name, now));
        if (!await payouts.TrySaveChangesAsync(ct)) return;

        var result = await provider.RefundAsync(
            new ProviderRefundRequest(refund.PaymentReference, refund.AmountMinor, refund.Currency, refund.Reason), ct);
        if (result.Outcome == ProviderOutcome.Unreachable)
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Refund);
            logger.LogWarning("Refund {RefundId}: provider unreachable, outcome unknown", refund.Id);
            await notifications.NotifyRoleAsync("Admin", "Refund needs checking",
                $"We couldn't confirm refund {refund.Id} ({Naira.Format(refund.AmountMinor)}) for order {refund.OrderId} with the payment provider. " +
                $"Check payment {refund.PaymentReference} on the provider's dashboard before retrying.",
                link: new NotificationLink(refund.OrderId), ct: ct);
            return;
        }
        await ApplyAsync(refund, result, ct);
    }

    private IDisposable? BeginRefundScope(Refund refund) =>
        logger.BeginScope(new Dictionary<string, object>
        {
            ["orderId"] = refund.OrderId,
            ["refundId"] = refund.Id,
            ["paymentReference"] = refund.PaymentReference
        });

    private async Task CheckAsync(Refund refund, CancellationToken ct)
    {
        if (refund.ProviderRefundId is null) return;
        await ApplyAsync(refund, await provider.GetRefundAsync(refund.ProviderRefundId, ct), ct);
    }

    private async Task ApplyAsync(Refund refund, ProviderRefundResult result, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        switch (result.Outcome)
        {
            case ProviderOutcome.Succeeded:
                refund.MarkPending(result.RefundId, now);
                refund.MarkProcessed(now);
                await payouts.TrySaveChangesAsync(ct);
                metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Refund);
                break;
            case ProviderOutcome.Pending:
                refund.MarkPending(result.RefundId, now);
                await payouts.TrySaveChangesAsync(ct);
                break;
            case ProviderOutcome.Failed:
            case ProviderOutcome.NotFound:
                var reason = result.Detail ?? "The provider refused the refund.";
                if (!refund.MarkFailed(reason, now)) break;
                payouts.Add(LedgerPostings.RefundReversed(refund, provider.Name, now));
                if (!await payouts.TrySaveChangesAsync(ct)) break;
                metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Refund);
                await notifications.NotifyRoleAsync("Admin", "Refund failed",
                    $"Refund {refund.Id} ({Naira.Format(refund.AmountMinor)}) for order {refund.OrderId} failed: {reason} The money is back in escrow.",
                    link: new NotificationLink(refund.OrderId), ct: ct);
                break;
        }
    }
}

/// <summary>
/// The payout worker's run: the escrow timer, then repairs (rider pay for finished trips, releases and refunds a
/// listener missed), then sending and following up payouts and refunds.
/// </summary>
public sealed class PayoutSweep(
    EscrowTimer timer,
    OrderEscrow escrow,
    TailorFit.Modules.Dispatch.Contracts.ICompletedTrips trips,
    TailorFit.Modules.Orders.Contracts.IOrderWorkflow orders,
    ILedgerQueries ledger,
    PayoutSender payoutSender,
    RefundSender refundSender,
    ILogger<PayoutSweep> logger,
    WishlistGiftService? wishlistGifts = null)
{
    private const int BatchSize = 200;
    private static readonly TimeSpan RepairWindow = TimeSpan.FromDays(30);

    public async Task RunAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        await Step("escrow timer", () => timer.RunAsync(now, ct));
        await Step("rider pay", () => RepairRiderPayAsync(now, ct));
        await Step("releases and refunds", () => RepairOrdersAsync(ct));
        if (wishlistGifts is not null)
            await Step("expired wishlist gifts", () => wishlistGifts.ExpireUnclaimedAsync(now, ct));
        await Step("payouts", () => payoutSender.SendQueuedAsync(ct));
        await Step("refunds", () => refundSender.SendQueuedAsync(ct));
        await Step("payout follow-up", () => payoutSender.CheckOutstandingAsync(ct));
        await Step("refund follow-up", () => refundSender.CheckOutstandingAsync(ct));
    }

    private async Task RepairRiderPayAsync(DateTimeOffset now, CancellationToken ct)
    {
        var finished = await trips.ListCompletedSinceAsync(now - RepairWindow, BatchSize, ct);
        var booked = await ledger.ExistingKeysAsync(finished.Select(t => $"rider:{t.TripId}").ToList(), ct);
        foreach (var trip in finished.Where(t => !booked.Contains($"rider:{t.TripId}")))
        {
            using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = trip.OrderId, ["tripId"] = trip.TripId });
            await escrow.BookRiderEarningAsync(trip, ct);
        }
    }

    private async Task RepairOrdersAsync(CancellationToken ct)
    {
        for (var skip = 0; ; skip += BatchSize)
        {
            var holding = await ledger.OrdersHoldingEscrowAsync(BatchSize, skip, ct);
            if (holding.Count == 0) break;
            foreach (var order in await orders.FindManyForPaymentAsync(holding, ct))
            {
                using var logScope = logger.BeginScope(new Dictionary<string, object> { ["orderId"] = order.OrderId });
                if (order.Status == "Completed") await escrow.ReleaseAsync(order.OrderId, ct);
                else if (order.Status == "Cancelled") await escrow.RefundCancelledAsync(order.OrderId, ct);
                else if (OrderEscrow.AdvanceDueStatuses.Contains(order.Status)) await escrow.PayAdvanceAsync(order.OrderId, ct);
            }
            if (holding.Count < BatchSize) break;
        }
    }

    private async Task Step(string name, Func<Task> step)
    {
        try
        {
            await step();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Payout sweep step {Step} failed; will retry next run.", name);
        }
    }
}

/// <summary>Admins list payouts, optionally for one user or in one status.</summary>
public sealed class ListPayouts(IPayoutRepository payouts)
{
    public async Task<Result<PagedResponse<PayoutResponse>>> HandleAsync(
        string? userId, string? status, PageRequest page, CancellationToken ct = default)
    {
        if (!PayoutMapper.TryParse<PayoutStatus>(status, out var filter))
            return Error.Validation($"status must be one of {string.Join(", ", Enum.GetNames<PayoutStatus>())}.");
        var (items, total) = await payouts.SearchPayoutsAsync(string.IsNullOrWhiteSpace(userId) ? null : userId.Trim(), filter, page, ct);
        return new PagedResponse<PayoutResponse>(items.Select(PayoutMapper.ToResponse).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>An admin holds a queued payout, or resumes a held or failed one. Audit-logged.</summary>
public sealed class ChangePayoutHold(IPayoutRepository payouts, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<PayoutResponse>> HoldAsync(string adminUserId, string payoutId, PayoutActionRequest request, CancellationToken ct = default) =>
        await ChangeAsync(adminUserId, payoutId, request, AuditActions.PayoutHeld, (p, reason, now) => p.Hold(reason, now), ct);

    public async Task<Result<PayoutResponse>> ResumeAsync(string adminUserId, string payoutId, PayoutActionRequest request, CancellationToken ct = default) =>
        await ChangeAsync(adminUserId, payoutId, request, AuditActions.PayoutResumed, (p, _, now) => p.Resume(now), ct);

    private async Task<Result<PayoutResponse>> ChangeAsync(
        string adminUserId, string payoutId, PayoutActionRequest request, string action, Func<Payout, string, DateTimeOffset, string?> change,
        CancellationToken ct)
    {
        var (reason, invalid) = PayoutMapper.Reason(request.Reason, Payout.MaxReasonLength);
        if (invalid is not null) return invalid;

        var payout = await payouts.FindPayoutAsync(payoutId, ct);
        if (payout is null) return Error.NotFound();
        var refusal = change(payout, reason!, clock.GetUtcNow());
        if (refusal is not null) return Error.Conflict(refusal);
        if (!await payouts.TrySaveChangesAsync(ct)) return Error.Conflict("The payout changed meanwhile. Reload and try again.");

        await audit.RecordAsync(adminUserId, action, AuditSubjectTypes.Payout, payout.Id, reason, ct);
        return PayoutMapper.ToResponse(payout);
    }
}

public sealed class GetPayoutFreeze(IPayoutRepository payouts)
{
    public async Task<PayoutFreezeResponse> HandleAsync(CancellationToken ct = default) => PayoutMapper.ToResponse(await payouts.GetControlAsync(ct));
}

/// <summary>The incident switch: freezing stops every transfer and refund until an admin unfreezes. Audit-logged, admins told.</summary>
public sealed class SetPayoutFreeze(IPayoutRepository payouts, IAuditLog audit, INotificationPublisher notifications, TimeProvider clock)
{
    public async Task<Result<PayoutFreezeResponse>> HandleAsync(string adminUserId, SetPayoutFreezeRequest request, CancellationToken ct = default)
    {
        var (reason, invalid) = PayoutMapper.Reason(request.Reason, PayoutControl.MaxReasonLength);
        if (invalid is not null) return invalid;

        var control = await payouts.GetControlAsync(ct);
        control.Set(request.Frozen, reason!, adminUserId, clock.GetUtcNow());
        if (!await payouts.TrySaveChangesAsync(ct)) return Error.Conflict("Someone else changed the switch. Reload and try again.");

        await audit.RecordAsync(adminUserId, request.Frozen ? AuditActions.PayoutsFrozen : AuditActions.PayoutsUnfrozen,
            AuditSubjectTypes.Payout, PayoutControl.SingletonId, reason, ct);
        await notifications.NotifyRoleAsync("Admin", request.Frozen ? "Payouts frozen" : "Payouts resumed",
            request.Frozen
                ? $"No transfers or refunds will leave TailorFit until payouts are unfrozen. Reason: {reason}"
                : $"Queued transfers and refunds will now go out. Reason: {reason}",
            ct: ct);
        return PayoutMapper.ToResponse(control);
    }
}

public sealed class GetTailorAdvance(IPayoutRepository payouts)
{
    public async Task<TailorAdvanceResponse> HandleAsync(CancellationToken ct = default) =>
        PayoutMapper.ToAdvanceResponse(await payouts.GetControlAsync(ct));
}

/// <summary>
/// Sets the part of a tailor's share paid once the fabric is with them (default 70%). Applies to advances paid from
/// now on; advances already paid are not changed. Audit-logged with the old and new percentage.
/// </summary>
public sealed class SetTailorAdvance(IPayoutRepository payouts, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<TailorAdvanceResponse>> HandleAsync(string adminUserId, SetTailorAdvanceRequest request, CancellationToken ct = default)
    {
        if (request.Percent is not (>= 0 and <= 100)) return Error.Validation("percent must be a whole number from 0 to 100.");
        var (reason, invalid) = PayoutMapper.Reason(request.Reason, PayoutControl.MaxReasonLength);
        if (invalid is not null) return invalid;

        var control = await payouts.GetControlAsync(ct);
        var before = control.TailorAdvanceBps / 100;
        control.SetTailorAdvance(request.Percent.Value * 100, adminUserId, clock.GetUtcNow());
        if (!await payouts.TrySaveChangesAsync(ct)) return Error.Conflict("Someone else changed the payout settings. Reload and try again.");

        await audit.RecordAsync(adminUserId, AuditActions.TailorAdvanceChanged, AuditSubjectTypes.Payout, PayoutControl.SingletonId,
            $"Tailor advance {before}% to {request.Percent}%. {reason}", ct);
        return PayoutMapper.ToAdvanceResponse(control);
    }
}
