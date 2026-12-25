using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

public interface IWishlistGiftRepository
{
    Task<WishlistGift?> FindByIdAsync(string giftId, CancellationToken ct = default);
    Task<WishlistGift?> FindByReferenceAsync(string reference, CancellationToken ct = default);
    Task<WishlistGift?> FindFundedAsync(string customerUserId, string designId, CancellationToken ct = default);
    Task<IReadOnlyList<WishlistGift>> ListFundedAsync(string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default);
    Task<IReadOnlyList<WishlistGift>> ListExpiredFundedAsync(DateTimeOffset now, int limit, CancellationToken ct = default);
    Task<bool> HasOtherFundedAsync(string customerUserId, string designId, string excludeGiftId, CancellationToken ct = default);
    Task<T> WithItemLockAsync<T>(string customerUserId, string designId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default);
    void Add(WishlistGift gift);
    void Add(Payment payment);
    void Add(Refund refund);
    void Add(LedgerTransaction transaction);
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>
/// Manages upfront wishlist gifts: well-wishers pay immediately via Paystack, funds sit safely in <c>gift:{Id}</c>,
/// and are applied automatically when the customer's order is accepted (or combined with a delivery balance payment),
/// or refunded back to the well-wisher if returned, duplicated, or left unclaimed after 30 days.
/// </summary>
public sealed class WishlistGiftService(
    IWishlistGiftRepository gifts,
    IPaymentRepository payments,
    IPayoutRepository payouts,
    IPaymentProvider provider,
    IOrderWorkflow orders,
    INotificationPublisher notifications,
    TimeProvider clock,
    ILogger<WishlistGiftService> logger,
    TailorFitMetrics? metrics = null) : IWishlistGifts
{
    private const int ExpireBatchSize = 50;

    public async Task<Result<PaymentCheckoutResponse>> StartAsync(StartWishlistGiftRequest request, CancellationToken ct = default)
    {
        var (guest, problem) = GuestPayer.Create(request.PayerName, request.PayerEmail);
        if (guest is null) return Error.Validation(problem);
        if (request.AmountMinor <= 0) return Error.Conflict("This item has no valid price to gift.");
        if (!provider.IsConfigured) return Error.Unavailable("Payments are not available right now.");

        if (await gifts.FindFundedAsync(request.CustomerUserId, request.DesignId, ct) is not null)
            return Error.Conflict("Someone has already gifted this item.");

        var gift = WishlistGift.Start(
            request.CustomerUserId, request.DesignId, request.DesignTitle, provider.Name,
            request.AmountMinor, request.Currency, guest, clock.GetUtcNow());
        var checkout = await provider.StartCheckoutAsync(
            new ProviderCheckoutRequest(gift.Reference, guest.Email, gift.AmountMinor, gift.Currency, gift.Id, request.ReturnUrl), ct);
        if (checkout is null)
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Initialise);
            return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
        }

        gift.CheckoutReady(checkout.AuthorizationUrl);
        gifts.Add(gift);
        if (!await gifts.TrySaveChangesAsync(ct)) return Error.Conflict("Try again.");
        metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Initialise);
        return new PaymentCheckoutResponse(
            gift.Id, gift.Reference, gift.Provider, checkout.AuthorizationUrl, checkout.AccessCode, gift.AmountMinor, gift.Currency, 0);
    }

    public async Task<Result<GuestPaymentStatus>> GetStatusAsync(string customerUserId, string reference, CancellationToken ct = default)
    {
        var gift = await gifts.FindByReferenceAsync(reference, ct);
        if (gift is null || gift.CustomerUserId != customerUserId) return Error.NotFound();

        if (gift.Status == WishlistGiftStatus.Pending)
        {
            var settled = await SettleAsync(reference, ct);
            if (settled.IsSuccess) gift = settled.Value!;
        }

        var status = gift.Status switch
        {
            WishlistGiftStatus.Funded or WishlistGiftStatus.Applied => "Succeeded",
            WishlistGiftStatus.Pending => "Pending",
            _ => "Failed"
        };
        return new GuestPaymentStatus(gift.Reference, gift.OrderId ?? gift.Id, status, gift.AmountMinor, gift.Currency);
    }

    public async Task<IReadOnlyList<WishlistGiftSummary>> ListFundedAsync(
        string customerUserId, IReadOnlyCollection<string> designIds, CancellationToken ct = default) =>
        (await gifts.ListFundedAsync(customerUserId, designIds, ct)).Select(ToSummary).ToList();

    public async Task<WishlistGiftSummary?> FindFundedAsync(string customerUserId, string designId, CancellationToken ct = default) =>
        await gifts.FindFundedAsync(customerUserId, designId, ct) is { } gift ? ToSummary(gift) : null;

    /// <summary>Verifies a gift charge with the payment provider and moves funds into <c>gift:{Id}</c>. Safe to call repeatedly.</summary>
    public async Task<Result<WishlistGift>> SettleAsync(string reference, CancellationToken ct = default)
    {
        var initial = await gifts.FindByReferenceAsync(reference, ct);
        if (initial is null) return Error.NotFound();
        if (initial.Status != WishlistGiftStatus.Pending) return initial;

        var transaction = await provider.VerifyAsync(reference, ct);
        if (transaction is null || transaction.IsNotFound)
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
            return Error.Unavailable("Couldn't confirm the payment with the provider.");
        }

        if (transaction.Succeeded && (transaction.AmountMinor != initial.AmountMinor || transaction.Currency != initial.Currency))
        {
            initial.MarkFailed($"Provider reported {transaction.AmountMinor} {transaction.Currency}, expected {initial.AmountMinor} {initial.Currency}.");
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
            logger.LogWarning("Wishlist gift {GiftId} amount mismatch: {Reason}", initial.Id, initial.FailureReason);
            await gifts.TrySaveChangesAsync(ct);
            await notifications.NotifyRoleAsync(
                "Admin", "Gift payment amount mismatch",
                $"Wishlist gift {initial.Reference} for design {initial.DesignId}: {initial.FailureReason}", ct: ct);
            return initial;
        }

        if (transaction.Failed)
        {
            initial.MarkFailed($"The provider reported the payment as {transaction.Status}.");
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
            await gifts.TrySaveChangesAsync(ct);
            return initial;
        }

        if (!transaction.Succeeded) return initial;

        var outcome = await gifts.WithItemLockAsync<(WishlistGift? Gift, bool NewlyFunded, bool Duplicate)>(initial.CustomerUserId, initial.DesignId, async token =>
        {
            var gift = await gifts.FindByReferenceAsync(reference, token);
            if (gift is null) return (Gift: (WishlistGift?)null, NewlyFunded: false, Duplicate: false);
            if (gift.Status != WishlistGiftStatus.Pending) return (gift, false, false);

            var now = clock.GetUtcNow();
            gift.MarkFunded(transaction.ProviderTransactionId ?? string.Empty, transaction.PaidAtUtc ?? now);
            gifts.Add(WishlistGiftPostings.Funded(gift, now));

            var duplicate = await gifts.HasOtherFundedAsync(gift.CustomerUserId, gift.DesignId, gift.Id, token);
            if (duplicate)
            {
                gift.MarkRefunded(now);
                gifts.Add(Refund.ForWishlistGift(
                    gift, $"gift-dup:{gift.Id}", gift.AmountMinor,
                    "Someone else already gifted this wishlist item; refunded automatically.", now));
            }

            if (!await gifts.TrySaveChangesAsync(token))
            {
                gift = await gifts.FindByReferenceAsync(reference, token);
                return (gift, false, false);
            }
            return (gift, !duplicate, duplicate);
        }, ct);

        if (outcome.Gift is null) return Error.Conflict("Try again.");

        if (outcome.NewlyFunded)
        {
            metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Verify);
            await notifications.NotifyUserAsync(
                outcome.Gift.CustomerUserId,
                "Customer",
                "Someone gifted you an item",
                $"{outcome.Gift.PayerName} paid {Naira.Format(outcome.Gift.AmountMinor)} for \"{outcome.Gift.DesignTitle}\" on your wishlist! " +
                "Open your wishlist to add your size and delivery details.",
                ct: ct);
        }
        else if (outcome.Duplicate)
        {
            logger.LogWarning("Duplicate wishlist gift {GiftId} for design {DesignId}; queued automatic refund", outcome.Gift.Id, outcome.Gift.DesignId);
            await notifications.NotifyRoleAsync(
                "Admin", "Duplicate wishlist gift auto-refunded",
                $"Wishlist gift {outcome.Gift.Reference} ({Naira.Format(outcome.Gift.AmountMinor)}) arrived after the item was already gifted; queued refund.",
                ct: ct);
        }

        return outcome.Gift;
    }

    /// <summary>
    /// When a tailor accepts an order for a design that has a funded wishlist gift:
    /// if the gift covers the full order total, moves the gift into escrow and marks the order Paid automatically;
    /// if the order total is higher (e.g. rider delivery added), tells the customer to pay only the remaining balance.
    /// </summary>
    public async Task TryApplyToAcceptedOrderAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is not { Status: "Accepted", IsFunded: false, DesignId: { } designId, TotalMinor: > 0 }) return;

        var existingGift = await gifts.FindFundedAsync(order.CustomerUserId, designId, ct);
        if (existingGift is null) return;

        if (existingGift.AmountMinor < order.TotalMinor)
        {
            var balance = order.TotalMinor - existingGift.AmountMinor;
            await notifications.NotifyUserAsync(
                order.CustomerUserId,
                "Customer",
                "Tailor accepted your gifted order",
                $"Your tailor accepted \"{order.Title}\"! {existingGift.PayerName}'s {Naira.Format(existingGift.AmountMinor)} gift is ready — " +
                $"pay the remaining {Naira.Format(balance)} to start.",
                link: new NotificationLink(order.OrderId),
                ct: ct);
            return;
        }

        var applied = await payouts.WithOrderLockAsync<(bool Applied, string PayerName, long Amount)>(orderId, async token =>
        {
            if (await payments.HasSucceededAsync(orderId, token)) return (Applied: false, PayerName: string.Empty, Amount: 0L);

            var gift = await gifts.FindByIdAsync(existingGift.Id, token);
            if (gift is not { Status: WishlistGiftStatus.Funded } || gift.AmountMinor < order.TotalMinor)
                return (false, string.Empty, 0L);

            var now = clock.GetUtcNow();
            var giftPayment = Payment.FromWishlistGift(gift, orderId, order.TotalMinor, order.TaxMinor, order.TaxAccount, now);
            gifts.Add(giftPayment);
            gifts.Add(LedgerTransaction.CaptureFromGift(giftPayment, gift.Id, now));

            var surplus = gift.AmountMinor - order.TotalMinor;
            if (surplus > 0)
            {
                gifts.Add(Refund.ForWishlistGift(
                    gift, $"gift-surplus:{gift.Id}", surplus,
                    "The order cost less than the wishlist gift; returning the difference.", now));
            }

            gift.MarkApplied(orderId, now);
            if (!await gifts.TrySaveChangesAsync(token)) return (false, string.Empty, 0L);
            return (true, gift.PayerName, order.TotalMinor);
        }, ct);

        if (!applied.Applied) return;

        var moved = await orders.ApplySystemTransitionAsync(orderId, "Paid", null, ct);
        if (moved.IsSuccess)
        {
            await notifications.NotifyUserAsync(
                order.CustomerUserId,
                "Customer",
                "Your gifted order is paid",
                $"Your order for \"{order.Title}\" is paid in full with {applied.PayerName}'s {Naira.Format(applied.Amount)} gift! Your tailor can now begin.",
                link: new NotificationLink(orderId),
                ct: ct);
        }
    }

    /// <summary>
    /// Called inside order payment settlement when the customer pays the remaining balance on a gifted order
    /// (e.g. delivery fees above the gift). Atomically moves the gift into escrow alongside the balance payment.
    /// Returns true when the gift is applied (or was already applied to this order); false if the gift is no longer funded.
    /// </summary>
    public async Task<bool> ApplyForBalancePaymentAsync(OrderPaymentInfo order, Payment balancePayment, CancellationToken ct = default)
    {
        if (balancePayment.WishlistGiftId is not { } giftId) return false;

        return await payouts.WithOrderLockAsync(order.OrderId, async token =>
        {
            var existing = await payments.ListForOrderAsync(order.OrderId, token);
            if (existing.Any(p => p.Status == PaymentStatus.Succeeded && p.IsFromWishlistGift && p.WishlistGiftId == giftId))
                return true;

            var gift = await gifts.FindByIdAsync(giftId, token);
            if (gift is not { Status: WishlistGiftStatus.Funded } || gift.CustomerUserId != order.CustomerUserId)
                return false;

            var needed = order.TotalMinor - balancePayment.AmountMinor;
            if (needed <= 0 || needed > gift.AmountMinor) return false;

            var giftTax = Math.Clamp(order.TaxMinor - balancePayment.TaxMinor, 0, needed - 1);
            var now = clock.GetUtcNow();
            var giftPayment = Payment.FromWishlistGift(gift, order.OrderId, needed, giftTax, order.TaxAccount, now);
            gifts.Add(giftPayment);
            gifts.Add(LedgerTransaction.CaptureFromGift(giftPayment, gift.Id, now));

            var surplus = gift.AmountMinor - needed;
            if (surplus > 0)
            {
                gifts.Add(Refund.ForWishlistGift(
                    gift, $"gift-surplus:{gift.Id}", surplus,
                    "The order needed less than the full wishlist gift; returning the difference.", now));
            }

            gift.MarkApplied(order.OrderId, now);
            return await gifts.TrySaveChangesAsync(token);
        }, ct);
    }

    public async Task<Result<bool>> ReturnToPayerAsync(string customerUserId, string designId, CancellationToken ct = default)
    {
        var returned = await gifts.WithItemLockAsync(customerUserId, designId, async token =>
        {
            var gift = await gifts.FindFundedAsync(customerUserId, designId, token);
            if (gift is null) return (WishlistGift?)null;

            var now = clock.GetUtcNow();
            gift.MarkRefunded(now);
            gifts.Add(Refund.ForWishlistGift(
                gift, $"gift-return:{gift.Id}", gift.AmountMinor,
                "The recipient returned the wishlist gift.", now));
            return await gifts.TrySaveChangesAsync(token) ? gift : null;
        }, ct);

        if (returned is null) return Error.NotFound("There is no unclaimed gift for this item.");

        await notifications.NotifyUserAsync(
            customerUserId,
            "Customer",
            "Wishlist gift returned",
            $"We're refunding {returned.PayerName}'s {Naira.Format(returned.AmountMinor)} gift for \"{returned.DesignTitle}\" back to them.",
            ct: ct);
        return true;
    }

    /// <summary>Refunds funded wishlist gifts that were not claimed within 30 days.</summary>
    public async Task ExpireUnclaimedAsync(DateTimeOffset now, CancellationToken ct = default)
    {
        var expired = await gifts.ListExpiredFundedAsync(now, ExpireBatchSize, ct);
        foreach (var candidate in expired)
        {
            var refunded = await gifts.WithItemLockAsync(candidate.CustomerUserId, candidate.DesignId, async token =>
            {
                var gift = await gifts.FindByIdAsync(candidate.Id, token);
                if (gift is not { Status: WishlistGiftStatus.Funded } || gift.ExpiresAtUtc is null || gift.ExpiresAtUtc > now)
                    return (WishlistGift?)null;

                gift.MarkRefunded(now);
                gifts.Add(Refund.ForWishlistGift(
                    gift, $"gift-expired:{gift.Id}", gift.AmountMinor,
                    "Wishlist gift expired unclaimed after 30 days.", now));
                return await gifts.TrySaveChangesAsync(token) ? gift : null;
            }, ct);

            if (refunded is not null)
            {
                await notifications.NotifyUserAsync(
                    refunded.CustomerUserId,
                    "Customer",
                    "Wishlist gift expired",
                    $"{refunded.PayerName}'s {Naira.Format(refunded.AmountMinor)} gift for \"{refunded.DesignTitle}\" wasn't used within 30 days, " +
                    "so we're refunding it back to them.",
                    ct: ct);
            }
        }
    }

    private static WishlistGiftSummary ToSummary(WishlistGift g) =>
        new(g.Id, g.DesignId, g.AmountMinor, g.Currency, g.PayerName, g.FundedAtUtc ?? g.CreatedAtUtc, g.ExpiresAtUtc);
}

/// <summary>Applies a funded wishlist gift as soon as the tailor accepts the customer's order.</summary>
public sealed class OrderGiftListener(WishlistGiftService gifts) : IOrderStatusChangedHandler
{
    public Task HandleAsync(OrderStatusChanged change, CancellationToken ct = default) =>
        change.ToStatus == "Accepted" ? gifts.TryApplyToAcceptedOrderAsync(change.OrderId, ct) : Task.CompletedTask;
}
