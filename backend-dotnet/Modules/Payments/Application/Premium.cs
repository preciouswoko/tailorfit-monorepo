using System.Globalization;
using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

/// <summary>TailorFit Premium (T25): settings, subscriptions and their verified charges.</summary>
public interface IPremiumRepository
{
    /// <summary>The settings, tracked; a default (off) row is added when none exists yet.</summary>
    Task<PremiumSettings> GetSettingsAsync(CancellationToken ct = default);

    /// <summary>The settings, untracked, or the defaults when none are saved.</summary>
    Task<PremiumSettings> ReadSettingsAsync(CancellationToken ct = default);

    Task<PremiumSubscription?> FindByUserAsync(string userId, CancellationToken ct = default);
    Task<PremiumSubscription?> FindByCheckoutReferenceAsync(string reference, CancellationToken ct = default);
    Task<PremiumSubscription?> FindBySubscriptionCodeAsync(string code, CancellationToken ct = default);

    /// <summary>The subscription linked to this provider customer, by customer code or numeric id.</summary>
    Task<PremiumSubscription?> FindByProviderCustomerAsync(string? customerCode, string? customerId, CancellationToken ct = default);

    Task<bool> ChargeExistsAsync(string reference, CancellationToken ct = default);
    Task<IReadOnlyList<SubscriptionCharge>> ListChargesAsync(string userId, CancellationToken ct = default);

    void Add(PremiumSubscription subscription);
    void Add(SubscriptionCharge charge);
    void Add(LedgerTransaction transaction);

    /// <summary>Saves, or returns false when another request saved the same change first (row version or unique key).</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

internal static class PremiumMapper
{
    public static PremiumSubscriptionResponse ToResponse(PremiumSubscription? s, PremiumSettings settings, bool providerConfigured, DateTimeOffset now) => new(
        s?.IsPremium(now) ?? false,
        (s?.Status(now) ?? SubscriptionStatus.None).ToString(),
        s?.IsPremium(now) == true ? s.PremiumUntil : null,
        s is { RenewsAutomatically: true } ? s.NextPaymentAtUtc : null,
        settings.Enabled && providerConfigured,
        settings.PriceMinor,
        settings.Currency,
        settings.FreeScansPerMonth,
        CanCancel(s),
        s?.PendingCheckoutReference is not null);

    public static bool CanCancel(PremiumSubscription? s) =>
        s is { RenewsAutomatically: true, ProviderSubscriptionCode: not null, ProviderEmailToken: not null };

    public static PremiumSettingsResponse ToResponse(PremiumSettings s) =>
        new(s.Enabled, s.PriceMinor, s.Currency, s.FreeScansPerMonth, s.ProviderPlanCode, s.UpdatedAtUtc, s.UpdatedByUserId);

    public static SubscriptionChargeResponse ToResponse(SubscriptionCharge c) =>
        new(c.Reference, c.AmountMinor, c.Currency, c.PaidAtUtc, c.PaidThroughUtc);
}

/// <summary>What Premium gives a user right now, for other modules.</summary>
public sealed class PremiumAccessReader(IPremiumRepository premium, TimeProvider clock) : IPremiumAccess
{
    public async Task<PremiumAccess> GetAsync(string userId, CancellationToken ct = default)
    {
        var settings = await premium.ReadSettingsAsync(ct);
        var subscription = await premium.FindByUserAsync(userId, ct);
        var now = clock.GetUtcNow();
        var isPremium = subscription?.IsPremium(now) ?? false;
        return new PremiumAccess(isPremium, isPremium ? subscription!.PremiumUntil : null, settings.FreeScansPerMonth);
    }
}

/// <summary>
/// Reloads a subscription from the provider: whether renewal is on, the next charge and the token needed to cancel.
/// Never decides whether the user is Premium; only verified charges do (<see cref="SettlePremiumCharge"/>).
/// </summary>
public sealed class SyncPremiumSubscription(IPremiumRepository premium, ISubscriptionProvider provider, TimeProvider clock)
{
    /// <summary>A subscription or invoice webhook. Unknown subscriptions are ignored; an unreachable provider is an error so it retries.</summary>
    public async Task<Result<bool>> HandleCodeAsync(string subscriptionCode, CancellationToken ct = default)
    {
        var lookup = await provider.FindSubscriptionAsync(subscriptionCode, ct);
        if (lookup.Outcome == ProviderOutcome.Unreachable) return Error.Unavailable("Couldn't reach the payment provider.");
        if (lookup.Subscription is not { } remote) return false;

        var local = await premium.FindBySubscriptionCodeAsync(subscriptionCode, ct)
            ?? await premium.FindByProviderCustomerAsync(remote.CustomerCode, remote.CustomerId, ct);
        if (local is null) return false;

        // An event about an older subscription of this customer (for example the one they cancelled before
        // subscribing again) must not replace the one we follow, unless it is the one that renews.
        if (local.ProviderSubscriptionCode is { } current && current != remote.Code && !IsRenewing(remote)) return false;

        Apply(local, remote);
        // Lost to another save: answer with an error so the provider sends the event again.
        return await premium.TrySaveChangesAsync(ct) ? true : Error.Conflict("Try again.");
    }

    private static bool IsRenewing(ProviderSubscription s) => s.Status is "active" or "attention";

    /// <summary>Finds and applies the provider's subscription for this user. Returns false when the provider couldn't be reached.</summary>
    public async Task<bool> RefreshAsync(PremiumSubscription local, CancellationToken ct = default)
    {
        ProviderSubscription? remote = null;
        if (local.ProviderSubscriptionCode is { } code)
        {
            var lookup = await provider.FindSubscriptionAsync(code, ct);
            if (lookup.Outcome == ProviderOutcome.Unreachable) return false;
            remote = lookup.Subscription;
        }
        // No code yet, or the one we follow no longer renews (the customer cancelled and subscribed again): look for the
        // customer's renewing subscription, preferring the plan of their latest checkout.
        if ((remote is null || !IsRenewing(remote)) && local.ProviderCustomerId is { } customerId)
        {
            var list = await provider.ListCustomerSubscriptionsAsync(customerId, ct);
            if (list is null) return false;
            var renewing = list.Where(IsRenewing).ToList();
            remote = renewing.FirstOrDefault(s => s.PlanCode is not null && s.PlanCode == local.PlanCode)
                ?? renewing.FirstOrDefault()
                ?? remote
                ?? list.FirstOrDefault(s => s.PlanCode is not null && s.PlanCode == local.PlanCode)
                ?? list.FirstOrDefault();
        }

        if (remote is not null) Apply(local, remote);
        else local.Touch(clock.GetUtcNow());
        return true;
    }

    private void Apply(PremiumSubscription local, ProviderSubscription remote)
    {
        local.LinkCustomer(remote.CustomerCode, remote.CustomerId, clock.GetUtcNow());
        local.Sync(remote.Code, remote.PlanCode, remote.Status, remote.EmailToken, remote.NextPaymentAtUtc, clock.GetUtcNow());
    }
}

/// <summary>
/// Settles one Premium charge (the first payment or a renewal) from what the provider itself reports, never from a
/// webhook body or the client: a successful charge on a subscription plan, for a customer we know, records the charge,
/// posts it to the ledger and pays for one more month. Safe to run any number of times for the same reference.
/// NotFound means the reference is not a Premium charge of ours.
/// </summary>
public sealed class SettlePremiumCharge(
    IPremiumRepository premium,
    IPaymentProvider payments,
    SyncPremiumSubscription sync,
    INotificationPublisher notifications,
    TimeProvider clock,
    ILogger<SettlePremiumCharge> logger,
    TailorFitMetrics? metrics = null)
{
    public async Task<Result<bool>> HandleAsync(string reference, CancellationToken ct = default)
    {
        if (await premium.ChargeExistsAsync(reference, ct)) return true;

        using var logScope = logger.BeginScope(new Dictionary<string, object> { ["paymentReference"] = reference });
        var pending = await premium.FindByCheckoutReferenceAsync(reference, ct);
        var transaction = await payments.VerifyAsync(reference, ct);
        if (transaction is null)
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
            // Transient provider outage/timeout: always return 503 so webhooks retry and never drop a renewal.
            return Error.Unavailable("Couldn't confirm the payment with the provider.");
        }
        if (transaction.IsNotFound)
        {
            // A checkout nobody finished is forgotten after a day; otherwise ask again later.
            if (pending is not null && pending.PendingCheckoutExpired(clock.GetUtcNow()))
            {
                pending.ClearPendingCheckout(clock.GetUtcNow());
                await premium.TrySaveChangesAsync(ct);
                return true;
            }
            // Not one of our checkouts and the provider doesn't know it: treat it as not ours.
            return pending is null ? Error.NotFound() : Error.Unavailable("Couldn't confirm the payment with the provider.");
        }

        // Our checkout reference first; then the provider's customer (renewals); then the user id we put in the checkout's
        // metadata, so a paid checkout that was replaced by a newer one before it settled is never lost.
        var subscription = pending
            ?? await premium.FindByProviderCustomerAsync(transaction.CustomerCode, transaction.CustomerId, ct)
            ?? (transaction.PremiumUserId is { Length: > 0 } premiumUserId ? await premium.FindByUserAsync(premiumUserId, ct) : null);
        if (subscription is null || (pending is null && transaction.PlanCode is null)) return Error.NotFound();

        var now = clock.GetUtcNow();
        if (!transaction.Succeeded)
        {
            if (transaction.Failed) metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
            if (pending is not null && (transaction.Failed || pending.PendingCheckoutExpired(now)))
            {
                pending.ClearPendingCheckout(now);
                await premium.TrySaveChangesAsync(ct);
            }
            return true;
        }

        var settings = await premium.ReadSettingsAsync(ct);
        // Only our Premium plans count: the plan of this customer's checkout or subscription, or the current plan.
        var knownPlan = transaction.PlanCode is { } plan && (plan == subscription.PlanCode || plan == settings.ProviderPlanCode);
        if (!knownPlan || transaction.AmountMinor <= 0 || transaction.Currency != settings.Currency)
        {
            logger.LogWarning("Premium charge {Reference} for subscription {SubscriptionId} isn't a Premium plan charge in {Currency}", reference, subscription.Id, settings.Currency);
            await notifications.NotifyRoleAsync("Admin", "Premium charge needs checking",
                $"Charge {reference} for user {subscription.UserId} was paid but isn't a {settings.Currency} Premium plan charge. Check it in Paystack and refund it if needed.",
                ct: ct);
            if (pending is not null) pending.ClearPendingCheckout(now);
            await premium.TrySaveChangesAsync(ct);
            return true;
        }

        var wasPremium = subscription.IsPremium(now);
        subscription.LinkCustomer(transaction.CustomerCode, transaction.CustomerId, now);
        var paidAt = transaction.PaidAtUtc ?? now;
        var paidThrough = subscription.RecordCharge(paidAt, reference, now);
        var charge = SubscriptionCharge.Record(
            subscription, reference, transaction.ProviderTransactionId, transaction.PlanCode, transaction.AmountMinor, transaction.Currency,
            paidAt, paidThrough, now);
        premium.Add(charge);
        premium.Add(SubscriptionPostings.Charged(charge, now));
        if (!await premium.TrySaveChangesAsync(ct))
        {
            // Another settlement of the same reference won the race.
            return await premium.ChargeExistsAsync(reference, ct) ? true : Error.Conflict("Try again.");
        }
        metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Verify);

        // Best effort: the subscription's code, renewal date and cancel token. A later webhook or sync fills them in otherwise.
        if (await sync.RefreshAsync(subscription, ct)) await premium.TrySaveChangesAsync(ct);

        if (!wasPremium)
        {
            await notifications.NotifyUserAsync(subscription.UserId, "Customer", "Welcome to TailorFit Premium",
                $"Premium is on until {paidThrough.ToString("d MMM yyyy", CultureInfo.InvariantCulture)}, and renews every month until you cancel. Scan as often as you like.",
                ct: ct);
        }
        return true;
    }
}

public sealed class GetMyPremium(IPremiumRepository premium, ISubscriptionProvider provider, SettlePremiumCharge settle, TimeProvider clock)
{
    public async Task<PremiumSubscriptionResponse> HandleAsync(string userId, CancellationToken ct = default)
    {
        var subscription = await premium.FindByUserAsync(userId, ct);
        if (subscription?.PendingCheckoutReference is { } reference)
        {
            await settle.HandleAsync(reference, ct);
            subscription = await premium.FindByUserAsync(userId, ct);
        }
        return PremiumMapper.ToResponse(subscription, await premium.ReadSettingsAsync(ct), provider.IsConfigured, clock.GetUtcNow());
    }
}

/// <summary>A customer starts paying for Premium on the current plan; the plan is made at the provider on first use.</summary>
public sealed class StartPremiumCheckout(
    IPremiumRepository premium, ISubscriptionProvider provider, SettlePremiumCharge settle, IUserDirectory users, TimeProvider clock, TailorFitMetrics? metrics = null)
{
    public async Task<Result<PremiumCheckoutResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        if (!provider.IsConfigured) return Error.Unavailable("Payments are not available right now.");

        // A checkout already started may have been paid: settle it before starting another, so it is never replaced
        // unconfirmed and the customer isn't subscribed twice.
        var subscription = await premium.FindByUserAsync(userId, ct);
        if (subscription?.PendingCheckoutReference is { } previous)
        {
            var settled = await settle.HandleAsync(previous, ct);
            if (!settled.IsSuccess && settled.Error!.Kind == ErrorKind.Unavailable)
                return Error.UpstreamFailure("Couldn't confirm your last payment with the provider. Try again.");
        }

        var settings = await premium.GetSettingsAsync(ct);
        if (!settings.Enabled) return Error.Conflict("Premium isn't available yet.");

        var now = clock.GetUtcNow();
        subscription = await premium.FindByUserAsync(userId, ct);
        if (subscription is not null && subscription.IsPremium(now) && subscription.RenewsAutomatically)
            return Error.Conflict("You already have Premium, and it renews automatically.");

        var contact = await users.GetContactAsync(userId, ct);
        if (contact is null) return Error.NotFound();

        if (settings.ProviderPlanCode is null)
        {
            var name = $"TailorFit Premium {settings.Currency} {(settings.PriceMinor / 100m).ToString("0.##", CultureInfo.InvariantCulture)} monthly";
            var planCode = await provider.CreateMonthlyPlanAsync(name, settings.PriceMinor, settings.Currency, ct);
            if (planCode is null) return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
            settings.UsePlan(planCode);
        }

        if (subscription is null)
        {
            subscription = PremiumSubscription.Create(userId, provider.Name, now);
            premium.Add(subscription);
        }

        var reference = $"TFP-{Guid.NewGuid():N}";
        var checkout = await provider.StartSubscriptionCheckoutAsync(
            new ProviderSubscriptionCheckoutRequest(reference, contact.Email, settings.ProviderPlanCode!, settings.PriceMinor, settings.Currency, userId), ct);
        if (checkout is null)
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Initialise);
            return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
        }

        subscription.StartCheckout(reference, settings.ProviderPlanCode!, now);
        if (!await premium.TrySaveChangesAsync(ct)) return Error.Conflict("Try again.");
        metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Initialise);
        return new PremiumCheckoutResponse(reference, checkout.AuthorizationUrl, checkout.AccessCode, settings.PriceMinor, settings.Currency);
    }
}

/// <summary>Turns renewal off at the provider. Premium lasts until the end of the paid month.</summary>
public sealed class CancelMyPremium(IPremiumRepository premium, ISubscriptionProvider provider, SyncPremiumSubscription sync, TimeProvider clock)
{
    public async Task<Result<PremiumSubscriptionResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var subscription = await premium.FindByUserAsync(userId, ct);
        if (!PremiumMapper.CanCancel(subscription)) return Error.Conflict("Premium isn't set to renew.");

        var outcome = await provider.DisableSubscriptionAsync(subscription!.ProviderSubscriptionCode!, subscription.ProviderEmailToken!, ct);
        if (outcome == ProviderOutcome.Unreachable) return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
        if (outcome == ProviderOutcome.Failed)
        {
            // Probably already off at the provider; reload what it says.
            await sync.RefreshAsync(subscription, ct);
            await premium.TrySaveChangesAsync(ct);
            if (PremiumMapper.CanCancel(subscription)) return Error.Conflict("The payment provider refused to cancel. Try again later.");
        }
        else
        {
            if (!await sync.RefreshAsync(subscription, ct) || subscription.RenewsAutomatically)
                subscription.Sync(subscription.ProviderSubscriptionCode!, null, "cancelled", null, null, clock.GetUtcNow());
            await premium.TrySaveChangesAsync(ct);
        }

        return PremiumMapper.ToResponse(subscription, await premium.ReadSettingsAsync(ct), provider.IsConfigured, clock.GetUtcNow());
    }
}

public sealed class GetMyPremiumManageLink(IPremiumRepository premium, ISubscriptionProvider provider)
{
    public async Task<Result<PremiumManageLinkResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        var subscription = await premium.FindByUserAsync(userId, ct);
        if (subscription?.ProviderSubscriptionCode is not { } code) return Error.Conflict("You don't have a Premium subscription yet.");
        var link = await provider.ManageLinkAsync(code, ct);
        return link is null ? Error.UpstreamFailure("The payment provider didn't respond. Try again.") : new PremiumManageLinkResponse(link);
    }
}

public sealed class GetPremiumSettings(IPremiumRepository premium)
{
    public async Task<PremiumSettingsResponse> HandleAsync(CancellationToken ct = default) =>
        PremiumMapper.ToResponse(await premium.ReadSettingsAsync(ct));
}

/// <summary>An admin changes the Premium price, switches it on or off, or changes the free scans per month (audit-logged).</summary>
public sealed class SavePremiumSettings(IPremiumRepository premium, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<PremiumSettingsResponse>> HandleAsync(string adminUserId, SavePremiumSettingsRequest request, CancellationToken ct = default)
    {
        if (request.Enabled is not { } enabled || request.PriceMinor is not { } price || request.FreeScansPerMonth is not { } freeScans)
            return Error.Validation("enabled, priceMinor, currency and freeScansPerMonth are required.");
        var currency = request.Currency?.Trim().ToUpperInvariant();
        if (PremiumSettings.Validate(price, currency, freeScans) is { } error) return Error.Validation(error);

        var settings = await premium.GetSettingsAsync(ct);
        var before = $"enabled={settings.Enabled}; price={settings.PriceMinor} {settings.Currency}; freeScans={settings.FreeScansPerMonth}";
        settings.Change(enabled, price, currency!, freeScans, adminUserId, clock.GetUtcNow());
        if (!await premium.TrySaveChangesAsync(ct)) return Error.Conflict("The settings changed meanwhile. Reload and try again.");

        await audit.RecordAsync(adminUserId, AuditActions.PremiumSettingsChanged, AuditSubjectTypes.PremiumSettings, settings.Id,
            $"{before} -> enabled={settings.Enabled}; price={settings.PriceMinor} {settings.Currency}; freeScans={settings.FreeScansPerMonth}", ct);
        return PremiumMapper.ToResponse(settings);
    }
}

public sealed class GetUserPremium(IPremiumRepository premium, ISubscriptionProvider provider, IUserDirectory users, TimeProvider clock)
{
    public async Task<Result<AdminPremiumSubscriptionResponse>> HandleAsync(string userId, CancellationToken ct = default)
    {
        if (await users.GetRoleAsync(userId, ct) is null) return Error.NotFound();
        var subscription = await premium.FindByUserAsync(userId, ct);
        return await premium.ToAdminResponseAsync(userId, subscription, provider.IsConfigured, clock.GetUtcNow(), ct);
    }
}

/// <summary>
/// Support's "paid but not Premium" fix: confirms a pending checkout and reloads the subscription from the provider
/// (audit-logged).
/// </summary>
public sealed class SyncUserPremium(
    IPremiumRepository premium,
    ISubscriptionProvider provider,
    SettlePremiumCharge settle,
    SyncPremiumSubscription sync,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<AdminPremiumSubscriptionResponse>> HandleAsync(string adminUserId, string userId, CancellationToken ct = default)
    {
        var subscription = await premium.FindByUserAsync(userId, ct);
        if (subscription is null) return Error.NotFound("This user never started a Premium checkout.");

        if (subscription.PendingCheckoutReference is { } reference)
        {
            var settled = await settle.HandleAsync(reference, ct);
            if (!settled.IsSuccess && settled.Error!.Kind == ErrorKind.Unavailable) return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
            subscription = await premium.FindByUserAsync(userId, ct) ?? subscription;
        }
        if (!await sync.RefreshAsync(subscription, ct)) return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
        await premium.TrySaveChangesAsync(ct);

        var now = clock.GetUtcNow();
        await audit.RecordAsync(adminUserId, AuditActions.PremiumSubscriptionSynced, AuditSubjectTypes.PremiumSubscription, subscription.Id,
            $"user={userId}; status={subscription.Status(now)}; providerStatus={subscription.ProviderStatus}; paidThrough={subscription.PaidThroughUtc:O}", ct);
        return await premium.ToAdminResponseAsync(userId, subscription, provider.IsConfigured, now, ct);
    }
}

internal static class AdminPremiumResponses
{
    public static async Task<AdminPremiumSubscriptionResponse> ToAdminResponseAsync(
        this IPremiumRepository premium, string userId, PremiumSubscription? subscription, bool providerConfigured, DateTimeOffset now,
        CancellationToken ct)
    {
        var settings = await premium.ReadSettingsAsync(ct);
        var charges = await premium.ListChargesAsync(userId, ct);
        return new AdminPremiumSubscriptionResponse(
            userId,
            PremiumMapper.ToResponse(subscription, settings, providerConfigured, now),
            subscription?.ProviderSubscriptionCode,
            subscription?.ProviderCustomerCode,
            subscription?.ProviderStatus,
            subscription?.LastSyncedAtUtc,
            charges.Select(PremiumMapper.ToResponse).ToList());
    }
}
