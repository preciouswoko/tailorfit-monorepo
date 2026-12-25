using Microsoft.Extensions.Logging;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;

namespace TailorFit.Modules.Payments.Application;

internal static class PaymentMapper
{
    public static PaymentResponse ToResponse(Payment p) => new(
        p.Id, p.OrderId, p.Reference, p.Provider, p.Status.ToString(), p.AmountMinor, p.Currency, p.TaxMinor, p.FailureReason, p.CreatedAtUtc, p.PaidAtUtc,
        p.PayerName);
}

/// <summary>The customer on an accepted order starts a hosted checkout for the order's price.</summary>
public sealed class StartOrderPayment(
    IOrderWorkflow orders, IPaymentRepository payments, IPaymentProvider provider, IUserDirectory users, TimeProvider clock, TailorFitMetrics? metrics = null,
    IWishlistGiftRepository? wishlistGifts = null, WishlistGiftService? giftService = null)
{
    public Task<Result<PaymentCheckoutResponse>> HandleAsync(string customerUserId, string orderId, CancellationToken ct = default) =>
        StartAsync(customerUserId, orderId, null, null, ct);

    /// <summary>
    /// The same checkout paid by a guest: they get the provider's receipt and are the one refunded, and land on
    /// <paramref name="returnUrl"/> afterwards. The caller has checked that the customer lets others pay for this order.
    /// </summary>
    public Task<Result<PaymentCheckoutResponse>> HandleForGuestAsync(
        string customerUserId, string orderId, GuestPayer guest, string returnUrl, CancellationToken ct = default) =>
        StartAsync(customerUserId, orderId, guest, returnUrl, ct);

    private async Task<Result<PaymentCheckoutResponse>> StartAsync(
        string customerUserId, string orderId, GuestPayer? guest, string? returnUrl, CancellationToken ct)
    {
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is null || order.CustomerUserId != customerUserId) return Error.NotFound();
        if (order.Status != "Accepted")
            return Error.Conflict(order.IsFunded ? "This order is already paid." : "An order can be paid once the tailor accepts it.");
        if (await payments.HasSucceededAsync(orderId, ct)) return Error.Conflict("This order is already paid.");
        if (order.TotalMinor <= 0) return Error.Conflict("This order has no checkout total. Place it again.");
        if (!provider.IsConfigured) return Error.Unavailable("Payments are not available right now.");

        var email = guest?.Email ?? (await users.GetContactAsync(customerUserId, ct))?.Email;
        if (email is null) return Error.NotFound();

        var amountMinor = order.TotalMinor;
        var taxMinor = order.TaxMinor;
        string? wishlistGiftId = null;

        if (guest is null && order.DesignId is not null && wishlistGifts is not null)
        {
            var gift = await wishlistGifts.FindFundedAsync(customerUserId, order.DesignId, ct);
            if (gift is not null)
            {
                if (gift.AmountMinor >= order.TotalMinor)
                {
                    if (giftService is not null) await giftService.TryApplyToAcceptedOrderAsync(orderId, ct);
                    return Error.Conflict("Your wishlist gift covers this order in full. Reload to see your paid order.");
                }
                amountMinor = order.TotalMinor - gift.AmountMinor;
                var giftTax = EscrowRelease.TaxInside(gift.AmountMinor, order.TotalMinor, order.TaxMinor);
                taxMinor = Math.Clamp(order.TaxMinor - giftTax, 0, Math.Max(0, amountMinor - 1));
                wishlistGiftId = gift.Id;
            }
        }

        var payment = Payment.Start(
            order.OrderId, customerUserId, provider.Name, amountMinor, order.Currency, clock.GetUtcNow(),
            taxMinor, taxMinor > 0 ? order.TaxAccount : null, guest, wishlistGiftId);
        var checkout = await provider.StartCheckoutAsync(
            new ProviderCheckoutRequest(payment.Reference, email, payment.AmountMinor, payment.Currency, payment.OrderId, returnUrl), ct);
        if (checkout is null)
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Initialise);
            return Error.UpstreamFailure("The payment provider didn't respond. Try again.");
        }

        payment.CheckoutReady(checkout.AuthorizationUrl);
        payments.Add(payment);
        if (!await payments.TrySaveChangesAsync(ct)) return Error.Conflict("Try again.");
        metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Initialise);
        return new PaymentCheckoutResponse(
            payment.Id, payment.Reference, payment.Provider, checkout.AuthorizationUrl, checkout.AccessCode, payment.AmountMinor, payment.Currency,
            payment.TaxMinor);
    }
}

/// <summary>
/// Settles a payment from what the provider itself reports (never from the webhook body or the client): the full amount
/// in the right currency moves the money into the order's escrow and the order to Paid. Safe to run any number of times
/// for the same reference, from webhooks and status checks at once.
/// </summary>
public sealed class SettlePayment(
    IPaymentRepository payments,
    IPaymentProvider provider,
    IOrderWorkflow orders,
    INotificationPublisher notifications,
    OrderEscrow escrow,
    TimeProvider clock,
    ILogger<SettlePayment> logger,
    TailorFitMetrics? metrics = null,
    WishlistGiftService? wishlistGifts = null)
{
    public async Task<Result<Payment>> HandleAsync(string reference, CancellationToken ct = default)
    {
        var payment = await payments.FindByReferenceAsync(reference, ct);
        if (payment is null) return Error.NotFound();

        using var logScope = logger.BeginScope(new Dictionary<string, object>
        {
            ["orderId"] = payment.OrderId,
            ["paymentReference"] = payment.Reference
        });

        if (payment.Status == PaymentStatus.Pending)
        {
            var transaction = await provider.VerifyAsync(reference, ct);
            if (transaction is null || transaction.IsNotFound)
            {
                metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
                return Error.Unavailable("Couldn't confirm the payment with the provider.");
            }

            if (transaction.Succeeded && (transaction.AmountMinor != payment.AmountMinor || transaction.Currency != payment.Currency))
            {
                payment.MarkFailed($"Provider reported {transaction.AmountMinor} {transaction.Currency}, expected {payment.AmountMinor} {payment.Currency}.");
                metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
                logger.LogWarning("Payment {PaymentId} amount mismatch: {Reason}", payment.Id, payment.FailureReason);
                await payments.TrySaveChangesAsync(ct);
                await notifications.NotifyRoleAsync(
                    "Admin", "Payment amount mismatch", $"Payment {payment.Reference} for order {payment.OrderId}: {payment.FailureReason}",
                    link: new NotificationLink(payment.OrderId), ct: ct);
                return payment;
            }

            if (transaction.Failed)
            {
                payment.MarkFailed($"The provider reported the payment as {transaction.Status}.");
                metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.Verify);
                await payments.TrySaveChangesAsync(ct);
                return payment;
            }

            if (!transaction.Succeeded) return payment;

            payment.MarkSucceeded(transaction.ProviderTransactionId ?? string.Empty, transaction.PaidAtUtc ?? clock.GetUtcNow());
            payments.Add(LedgerTransaction.Capture(payment, clock.GetUtcNow()));
            if (!await payments.TrySaveChangesAsync(ct))
            {
                // Another settlement of the same reference won the race; carry on from what it saved.
                payment = await payments.FindByReferenceAsync(reference, ct);
                if (payment is null || payment.Status != PaymentStatus.Succeeded) return Error.Conflict("Try again.");
            }
            else
            {
                metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.Verify);
            }
        }

        if (payment.Status == PaymentStatus.Succeeded) await MarkOrderPaidAsync(payment, ct);
        return payment;
    }

    private async Task MarkOrderPaidAsync(Payment payment, CancellationToken ct)
    {
        var order = await orders.FindForPaymentAsync(payment.OrderId, ct);
        if (order is null) return;

        // If this was the customer's balance payment on a gifted order, attach the gift into escrow first.
        if (payment.WishlistGiftId is not null && !payment.IsFromWishlistGift)
        {
            if (wishlistGifts is null || !await wishlistGifts.ApplyForBalancePaymentAsync(order, payment, ct))
            {
                logger.LogWarning("Balance payment {PaymentId} for order {OrderId} could not attach gift {GiftId}; queueing refund",
                    payment.Id, order.OrderId, payment.WishlistGiftId);
                await escrow.RefundDuplicatePaymentAsync(order, payment, ct);
                return;
            }
        }

        var succeeded = (await payments.ListForOrderAsync(payment.OrderId, ct))
            .Where(p => p.Status == PaymentStatus.Succeeded)
            .OrderBy(p => p.PaidAtUtc ?? p.CreatedAtUtc)
            .ThenBy(p => p.Id)
            .ToList();

        var kept = new List<Payment>();
        if (succeeded.Count > 0)
        {
            kept.Add(succeeded[0]);
            if (succeeded[0].WishlistGiftId is { } pairGiftId)
            {
                var partner = succeeded.Skip(1).FirstOrDefault(p =>
                    p.WishlistGiftId == pairGiftId && p.IsFromWishlistGift != succeeded[0].IsFromWishlistGift);
                if (partner is not null && succeeded[0].AmountMinor + partner.AmountMinor == order.TotalMinor)
                    kept.Add(partner);
            }
        }
        var keptIds = kept.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        // The earliest payment (or valid gift + balance pair) stays; any extra payment is refunded automatically.
        foreach (var duplicate in succeeded.Where(p => !keptIds.Contains(p.Id)))
        {
            logger.LogWarning("Duplicate payment {PaymentId} succeeded for order {OrderId}; queueing automatic refund", duplicate.Id, order.OrderId);
            await escrow.RefundDuplicatePaymentAsync(order, duplicate, ct);
        }
        if (kept.Count > 0 && !keptIds.Contains(payment.Id)) return;

        if (order.IsFunded) return;

        if (order.Status == "Accepted")
        {
            var moved = await orders.ApplySystemTransitionAsync(order.OrderId, "Paid", null, ct);
            if (moved.IsSuccess)
            {
                if (payment.IsFromGuest)
                    await notifications.NotifyUserAsync(order.CustomerUserId, "Customer", "Someone paid for you",
                        $"{payment.PayerName} paid {Naira.Format(payment.AmountMinor)} for \"{order.Title}\".",
                        link: new NotificationLink(order.OrderId), ct: ct);
                return;
            }
            order = await orders.FindForPaymentAsync(payment.OrderId, ct);
            if (order is null || order.IsFunded) return;
        }

        // Paid for an order that can no longer take money (cancelled meanwhile): it goes straight back to the customer.
        logger.LogWarning("Payment {PaymentId} succeeded for order {OrderId} in state {Status}; refunding", payment.Id, order.OrderId, order.Status);
        if (order.Status == "Cancelled")
        {
            await escrow.RefundCancelledAsync(order.OrderId, ct);
            return;
        }
        await notifications.NotifyRoleAsync(
            "Admin", "Refund needed",
            $"Payment {payment.Reference} arrived for order {order.OrderId}, which is {order.Status}. The money is held in escrow; refund it.",
            link: new NotificationLink(order.OrderId), ct: ct);
    }
}

/// <summary>
/// A provider's webhook. Fails closed: no secret or a bad signature means nothing is read. Charge, transfer and refund
/// events only prompt a check with the provider's own API; the body never decides anything.
/// </summary>
public sealed class HandlePaymentWebhook(
    IPaymentProvider provider,
    SettlePayment settle,
    PayoutSender payouts,
    RefundSender refunds,
    SettlePremiumCharge premiumCharges,
    SyncPremiumSubscription premiumSync,
    ILogger<HandlePaymentWebhook> logger,
    TailorFitMetrics? metrics = null,
    WishlistGiftService? wishlistGifts = null)
{
    public async Task<Result<bool>> HandleAsync(byte[] rawBody, string? signature, CancellationToken ct = default)
    {
        if (!provider.IsConfigured) return Error.Unavailable();
        if (!provider.IsValidWebhook(rawBody, signature))
        {
            metrics?.RecordPaymentFailed(TailorFitMetrics.PaymentStages.WebhookSignature);
            return Error.Unauthorized();
        }
        metrics?.RecordPaymentSucceeded(TailorFitMetrics.PaymentStages.WebhookSignature);

        var webhook = provider.ReadWebhook(rawBody);
        if (webhook is null) return Error.Validation("Unreadable event.");
        if (webhook is { IsTransfer: true, Reference: { Length: > 0 } transfer })
        {
            await payouts.CheckByReferenceAsync(transfer, ct);
            return true;
        }
        if (webhook is { IsRefund: true, Reference: { Length: > 0 } refunded })
        {
            await refunds.CheckForPaymentAsync(refunded, webhook.ProviderRefundId, ct);
            return true;
        }
        if (webhook is { IsSubscription: true, SubscriptionCode: { } code })
        {
            var synced = await premiumSync.HandleCodeAsync(code, ct);
            return synced.IsSuccess ? true : synced.Error!;
        }
        if (!webhook.IsChargeSucceeded || string.IsNullOrWhiteSpace(webhook.Reference)) return true;

        var settled = await settle.HandleAsync(webhook.Reference, ct);
        if (settled.IsSuccess) return true;
        if (settled.Error!.Kind == ErrorKind.NotFound)
        {
            if (wishlistGifts is not null)
            {
                var gift = await wishlistGifts.SettleAsync(webhook.Reference, ct);
                if (gift.IsSuccess) return true;
                if (gift.Error!.Kind != ErrorKind.NotFound) return gift.Error;
            }
            // Not an order payment or wishlist gift: perhaps a Premium charge (first payment or a monthly renewal).
            var premium = await premiumCharges.HandleAsync(webhook.Reference, ct);
            if (premium.IsSuccess) return true;
            if (premium.Error!.Kind != ErrorKind.NotFound) return premium.Error;
            logger.LogWarning("{Provider} webhook for unknown reference {Reference}", provider.Name, webhook.Reference);
            return true;
        }

        // Not confirmed yet: answer with an error so the provider sends the event again later.
        return settled.Error;
    }
}

/// <summary>The customer (after checkout) or an admin checks a payment. A pending one is confirmed with the provider first.</summary>
public sealed class GetPayment(IPaymentRepository payments, SettlePayment settle)
{
    public async Task<Result<PaymentResponse>> HandleAsync(string userId, string role, string reference, CancellationToken ct = default)
    {
        var payment = await payments.FindByReferenceAsync(reference, ct);
        if (payment is null || (role != "Admin" && payment.CustomerUserId != userId)) return Error.NotFound();

        if (payment.Status == PaymentStatus.Pending)
        {
            var settled = await settle.HandleAsync(reference, ct);
            if (settled.IsSuccess) payment = settled.Value!;
        }
        return PaymentMapper.ToResponse(payment);
    }
}

/// <summary>Lets the wishlist (or another module) take a guest's payment for a customer's order.</summary>
public sealed class GuestOrderPayments(StartOrderPayment start, IPaymentRepository payments, SettlePayment settle) : IGuestOrderPayments
{
    public async Task<Result<PaymentCheckoutResponse>> StartAsync(GuestPaymentRequest request, CancellationToken ct = default)
    {
        var (guest, problem) = GuestPayer.Create(request.PayerName, request.PayerEmail);
        if (guest is null) return Error.Validation(problem);
        return await start.HandleForGuestAsync(request.CustomerUserId, request.OrderId, guest, request.ReturnUrl, ct);
    }

    public async Task<Result<GuestPaymentStatus>> GetStatusAsync(string customerUserId, string reference, CancellationToken ct = default)
    {
        var payment = await payments.FindByReferenceAsync(reference, ct);
        if (payment is null || !payment.IsFromGuest || payment.CustomerUserId != customerUserId) return Error.NotFound();

        if (payment.Status == PaymentStatus.Pending)
        {
            var settled = await settle.HandleAsync(reference, ct);
            if (settled.IsSuccess) payment = settled.Value!;
        }
        return new GuestPaymentStatus(payment.Reference, payment.OrderId, payment.Status.ToString(), payment.AmountMinor, payment.Currency);
    }
}

/// <summary>Admin view of one order's money: payments, ledger entries, escrow, payouts and refunds.</summary>
public sealed class GetOrderMoney(IOrderWorkflow orders, IPaymentRepository payments, ILedgerQueries ledger, IPayoutRepository payouts)
{
    public async Task<Result<OrderMoneyResponse>> HandleAsync(string orderId, CancellationToken ct = default)
    {
        var order = await orders.FindForPaymentAsync(orderId, ct);
        if (order is null) return Error.NotFound();

        var entries = await ledger.EntriesForOrderAsync(orderId, ct);
        return new OrderMoneyResponse(
            order.OrderId, order.Status, order.PriceMinor, order.TotalMinor, order.TaxMinor, await ledger.EscrowBalanceAsync(orderId, ct),
            (await payments.ListForOrderAsync(orderId, ct)).Select(PaymentMapper.ToResponse).ToList(),
            entries.Select(e => new LedgerEntryResponse(
                e.Transaction.Id, e.Transaction.Kind.ToString(), e.Entry.Account, e.Entry.AmountMinor, e.Transaction.Description,
                e.Transaction.CreatedAtUtc)).ToList(),
            (await payouts.ListPayoutsForOrderAsync(orderId, ct)).Select(PayoutMapper.ToResponse).ToList(),
            (await payouts.ListRefundsForOrderAsync(orderId, ct)).Select(PayoutMapper.ToResponse).ToList());
    }
}

public sealed class Escrow(ILedgerQueries ledger) : IEscrow
{
    public Task<long> GetBalanceAsync(string orderId, CancellationToken ct = default) => ledger.EscrowBalanceAsync(orderId, ct);
}
