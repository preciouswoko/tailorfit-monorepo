using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Compliance.Contracts;
using TailorFit.Modules.Dispatch.Contracts;
using TailorFit.Modules.Notification.Contracts;
using TailorFit.Modules.Orders.Application;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Payments.Application;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Pricing.Domain;
using Xunit;
using static TailorFit.Api.Tests.Integration.CheckoutTests;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T24: the tailor's advance once the fabric is with them, escrow release on confirmed receipt or by timer, payouts by
/// transfer, refunds and the freeze switch.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class PayoutTests(TailorFitApiFactory api)
{
    private const long Price = 60_000_00;
    private static readonly long GarmentTax = CheckoutCalculator.IncludedTax(Price, Unit.OrderTransitionTests.VatBps);
    private static readonly long Total = Unit.OrderTransitionTests.ChargesFor(Price, false).TotalMinor;
    private static readonly long Tax = Unit.OrderTransitionTests.ChargesFor(Price, false).TaxMinor;
    private static readonly long TailorShare = (long)Math.Round((Price - GarmentTax) * 0.8m, MidpointRounding.AwayFromZero);
    private static readonly long Advance = (long)Math.Round(TailorShare * 0.7m, MidpointRounding.AwayFromZero);
    private static readonly long Balance = TailorShare - Advance;

    [Fact]
    public async Task The_tailor_gets_70_percent_when_work_starts_and_the_rest_when_the_customer_confirms_receipt()
    {
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        var account = await BankAsync(tailor);

        // No fabric to collect: issuing the timeline is when the tailor starts work, so the advance is due.
        await MoveAsync(tailor, orderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        var advance = Assert.Single((await MoneyAsync(orderId)).Payouts!);
        Assert.Equal(("Tailor", "TailorAdvance", Advance, "Queued"), (advance.Kind, advance.Purpose, advance.AmountMinor, advance.Status));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Part payment released");
        await SweepAsync();
        Assert.Equal(Advance, Assert.Single(api.Paystack.TransfersTo(FakePaystack.RecipientFor(account))).AmountMinor);
        Assert.Equal(Total - Tax - Advance, (await MoneyAsync(orderId)).EscrowBalanceMinor);

        await DeliverAsync(tailor, orderId, fromTimeline: true);
        Assert.Single((await MoneyAsync(orderId)).Payouts!);

        var confirmed = await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null);
        Assert.Equal(HttpStatusCode.OK, confirmed.StatusCode);
        Assert.Equal("Completed", (await confirmed.Content.ReadFromJsonAsync<OrderTimelineResponse>())!.Status);

        var money = await MoneyAsync(orderId);
        Assert.Equal(0, money.EscrowBalanceMinor);
        var balance = Assert.Single(money.Payouts!, p => p.Purpose == "TailorBalance");
        Assert.Equal(("Tailor", Balance, "Queued", tailor.UserId), (balance.Kind, balance.AmountMinor, balance.Status, balance.UserId));
        // TailorFit keeps the rest of the escrow (commission and the delivery money no rider earned).
        Assert.Contains(money.Ledger, e => e.Account == "revenue:platform" && e.AmountMinor == -(Total - Tax - TailorShare));
        Assert.Contains(money.Ledger, e => e.Account == $"payable:{tailor.UserId}" && e.AmountMinor == -Advance);
        Assert.Contains(money.Ledger, e => e.Account == $"payable:{tailor.UserId}" && e.AmountMinor == -Balance);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Payment released" && n.Body.Contains("balance"));

        await SweepAsync();
        var sent = api.Paystack.TransfersTo(FakePaystack.RecipientFor(account));
        Assert.Equal(new[] { Advance, Balance }.Order(), sent.Select(t => t.AmountMinor).Order());
        var paid = await MineAsync(tailor);
        Assert.Equal(2, paid.Items.Count);
        Assert.All(paid.Items, p => Assert.Equal("Paid", p.Status));
        Assert.Equal(TailorShare, paid.Items.Sum(p => p.AmountMinor));
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "You've been paid");

        // Running again sends nothing twice; the books agree.
        await SweepAsync();
        Assert.Equal(2, api.Paystack.TransfersTo(FakePaystack.RecipientFor(account)).Count);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.Detail.Contains(tailor.UserId));
    }

    [Fact]
    public async Task Confirm_receipt_is_only_for_the_order_customer_once_it_is_delivered()
    {
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        var stranger = await api.CreateClientAsync(TestRoles.Customer);

        Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
        await DeliverAsync(tailor, orderId);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await tailor.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
        Assert.Equal("TailorAdvance", Assert.Single((await MoneyAsync(orderId)).Payouts!).Purpose);
    }

    [Fact]
    public async Task A_delivered_order_completes_by_itself_three_days_later_and_releases_its_escrow()
    {
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        await DeliverAsync(tailor, orderId);

        await SweepAsync(DateTimeOffset.UtcNow.AddDays(2));
        Assert.Equal("Delivered", (await TimelineAsync(customer, orderId)).Status);

        await SweepAsync(DateTimeOffset.UtcNow.AddDays(3).AddMinutes(1));
        var timeline = await TimelineAsync(customer, orderId);
        Assert.Equal("Completed", timeline.Status);
        Assert.Equal(("System", "Completed"), (timeline.Events[^1].Actor, timeline.Events[^1].ToStatus));
        Assert.Contains("3 days after delivery", timeline.Events[^1].Reason);
        Assert.Equal(Balance, Assert.Single((await MoneyAsync(orderId)).Payouts!, p => p.Purpose == "TailorBalance").AmountMinor);
    }

    [Fact]
    public async Task Riders_are_paid_per_finished_trip_and_the_unused_extras_buffer_goes_back_to_the_customer()
    {
        // Away from the places TailorMatchingTests uses: it counts every tailor near them.
        var place = (Lat: 30 + Random.Shared.Next(1, 400) * 0.1, Lng: 60 + Random.Shared.Next(1, 400) * 0.1);
        var (fabricRider, _) = await TestRiders.OnlineAtAsync(api, place.Lat, place.Lng);
        var (tailor, design) = await PublishedDesignAsync(api, Price, place.Lat + 0.03, place.Lng + 0.03);
        var (garmentRider, _) = await TestRiders.OnlineAtAsync(api, place.Lat + 0.031, place.Lng + 0.03);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var at = new OrderAddressDto("Home", "Payoutville", "Lagos", "NG", null, "+2348012345678", null, place.Lat, place.Lng);
        var placed = await customer.Http.PostAsJsonAsync("/api/orders",
            new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), at, at with { Line = "Fabric market" }, null, AcceptCancellationTerms: true));
        Assert.True(placed.StatusCode == HttpStatusCode.Created, await placed.Content.ReadAsStringAsync());
        var order = (await placed.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
        await MoveAsync(tailor, order.OrderId, "Accepted");
        var reference = await PayAsync(customer, order.OrderId);

        await AcceptOfferAsync(fabricRider);
        await TestHandovers.HandOverAsync(api, fabricRider, customer, order.OrderId, "pickup");
        Assert.Empty((await MoneyAsync(order.OrderId)).Payouts!);
        await TestHandovers.HandOverAsync(api, fabricRider, tailor, order.OrderId, "dropoff");
        // The verified handover put the fabric with the tailor: the rider is paid for the trip and the tailor gets their advance.
        var early = (await MoneyAsync(order.OrderId)).Payouts!;
        var fabricPay = Assert.Single(early, p => p.Kind == "Rider");
        Assert.Equal(("TripPay", fabricRider.UserId), (fabricPay.Purpose, fabricPay.UserId));
        Assert.Equal(("TailorAdvance", Advance), Assert.Single(early, p => p.Kind == "Tailor") is var a ? (a.Purpose, a.AmountMinor) : default);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Part payment released");
        Assert.Contains(await InboxAsync(fabricRider), n => n.Title == "Trip pay earned");

        await MoveAsync(tailor, order.OrderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, order.OrderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, order.OrderId);
        await AcceptOfferAsync(garmentRider);
        await TestHandovers.HandOverAsync(api, garmentRider, tailor, order.OrderId, "pickup");
        await TestHandovers.HandOverAsync(api, garmentRider, customer, order.OrderId, "dropoff");
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{order.OrderId}/confirm-receipt", null)).StatusCode);

        var money = await MoneyAsync(order.OrderId);
        Assert.Equal(["TailorAdvance", "TailorBalance", "TripPay", "TripPay"], money.Payouts!.Select(p => p.Purpose).Order());
        Assert.Equal(TailorShare, money.Payouts!.Where(p => p.Kind == "Tailor").Sum(p => p.AmountMinor));
        Assert.All(money.Payouts!.Where(p => p.Kind == "Rider"), p => Assert.Equal(fabricPay.AmountMinor, p.AmountMinor));
        var extras = order.Charges!.Lines.SingleOrDefault(l => l.Kind == "DeliveryExtras")?.AmountMinor ?? 0;
        if (extras > 0)
        {
            var refund = Assert.Single(money.Refunds!);
            Assert.Equal(("ExtrasBuffer", extras, 0L, "Queued"), (refund.Kind, refund.AmountMinor, refund.TaxMinor, refund.Status));
            Assert.Equal(extras, money.EscrowBalanceMinor);
        }

        await BankAsync(fabricRider);
        await BankAsync(garmentRider);
        await BankAsync(tailor);
        await SweepAsync();
        money = await MoneyAsync(order.OrderId);
        Assert.All(money.Payouts!, p => Assert.Equal("Paid", p.Status));
        Assert.Equal(0, money.EscrowBalanceMinor);
        if (extras > 0) Assert.Equal(extras, Assert.Single(api.Paystack.RefundsFor(reference)).AmountMinor);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == order.OrderId);
    }

    [Fact]
    public async Task Freezing_payouts_stops_every_transfer_and_refund_until_an_admin_unfreezes()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var account = await BankAsync(tailor);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        await DeliverAsync(tailor, orderId);
        var (_, cancelledId, cancelledReference) = await PaidOrderAsync(tailor);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PutAsJsonAsync("/api/admin/payouts/freeze", new SetPayoutFreezeRequest(true, " "))).StatusCode);
        var frozen = await FreezeAsync(admin, true, "Suspected account takeover");
        Assert.True(frozen.Frozen);
        try
        {
            Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
            await MoveAsync(admin, cancelledId, "Cancelled", reason: "Tailor closed shop");
            await SweepAsync();

            // The ledger still records what is owed; nothing leaves.
            Assert.Equal(["Queued", "Queued"], (await MoneyAsync(orderId)).Payouts!.Select(p => p.Status));
            Assert.Equal("Queued", Assert.Single((await MoneyAsync(cancelledId)).Refunds!).Status);
            Assert.Empty(api.Paystack.TransfersTo(FakePaystack.RecipientFor(account)));
            Assert.Empty(api.Paystack.RefundsFor(cancelledReference));
            Assert.True((await admin.Http.GetFromJsonAsync<PayoutFreezeResponse>("/api/admin/payouts/freeze"))!.Frozen);
        }
        finally
        {
            await FreezeAsync(admin, false, "Incident closed");
        }

        await SweepAsync();
        Assert.Equal(["Paid", "Paid"], (await MoneyAsync(orderId)).Payouts!.Select(p => p.Status));
        Assert.Equal(Total, Assert.Single(api.Paystack.RefundsFor(cancelledReference)).AmountMinor);
        var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>("/api/admin/audit?subjectType=Payout&pageSize=50");
        Assert.Contains(audit!.Items, e => e.Action == AuditActions.PayoutsFrozen && e.Details == "Suspected account takeover");
        Assert.Contains(audit.Items, e => e.Action == AuditActions.PayoutsUnfrozen);
    }

    [Fact]
    public async Task A_failed_transfer_is_reversed_and_an_admin_can_retry_it()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var account = await BankAsync(tailor);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        await DeliverAsync(tailor, orderId);
        await SweepAsync(); // the advance goes out normally
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);

        // Paystack accepts the balance transfer, then reports it failed (webhook; the body is checked with the verify API).
        api.Paystack.NextTransferStatus = "pending";
        try
        {
            await SweepAsync();
        }
        finally
        {
            api.Paystack.NextTransferStatus = "success";
        }
        var transfer = Assert.Single(api.Paystack.TransfersTo(FakePaystack.RecipientFor(account)), t => t.AmountMinor == Balance);
        Assert.Equal("Sent", (await BalancePayoutAsync(orderId)).Status);
        api.Paystack.SetTransferStatus(transfer.Reference, "failed");
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.Event("transfer.failed", new { reference = transfer.Reference }))).StatusCode);

        var failed = await BalancePayoutAsync(orderId);
        Assert.Equal("Failed", failed.Status);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Payout failed" && n.Body.Contains(failed.PayoutId));
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.Detail.Contains(tailor.UserId));

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync($"/api/admin/payouts/{failed.PayoutId}/resume", new PayoutActionRequest(""))).StatusCode);
        var resumed = await admin.Http.PostAsJsonAsync($"/api/admin/payouts/{failed.PayoutId}/resume", new PayoutActionRequest("Bank fixed"));
        Assert.Equal("Queued", (await resumed.Content.ReadFromJsonAsync<PayoutResponse>())!.Status);
        await SweepAsync();

        var paid = await BalancePayoutAsync(orderId);
        Assert.Equal(("Paid", 2), (paid.Status, paid.Attempts));
        Assert.Equal(2, api.Paystack.TransfersTo(FakePaystack.RecipientFor(account)).Count(t => t.AmountMinor == Balance));
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId || m.Detail.Contains(tailor.UserId));
    }

    [Fact]
    public async Task Payouts_wait_for_a_bank_account_and_admins_can_hold_and_resume_them()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        await DeliverAsync(tailor, orderId);
        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);

        await SweepAsync();
        var mine = (await MineAsync(tailor)).Items;
        Assert.Equal(2, mine.Count);
        Assert.All(mine, p => Assert.Contains("bank account", p.BlockedReason));
        var waiting = Assert.Single(mine, p => p.Purpose == "TailorBalance");
        Assert.Equal("Queued", waiting.Status);
        Assert.Contains("bank account", waiting.BlockedReason);
        Assert.Contains(await InboxAsync(tailor), n => n.Title == "Payout waiting");

        var held = await admin.Http.PostAsJsonAsync($"/api/admin/payouts/{waiting.PayoutId}/hold", new PayoutActionRequest("Customer complaint"));
        Assert.Equal("Held", (await held.Content.ReadFromJsonAsync<PayoutResponse>())!.Status);
        Assert.Equal(HttpStatusCode.Conflict,
            (await admin.Http.PostAsJsonAsync($"/api/admin/payouts/{waiting.PayoutId}/hold", new PayoutActionRequest("Again"))).StatusCode);
        var account = await BankAsync(tailor);
        await SweepAsync();
        // Only the advance, which isn't held, goes out.
        Assert.Equal(Advance, Assert.Single(api.Paystack.TransfersTo(FakePaystack.RecipientFor(account))).AmountMinor);

        await admin.Http.PostAsJsonAsync($"/api/admin/payouts/{waiting.PayoutId}/resume", new PayoutActionRequest("Complaint resolved"));
        await SweepAsync();
        Assert.All((await MineAsync(tailor)).Items, p => Assert.Equal("Paid", p.Status));

        var list = await admin.Http.GetFromJsonAsync<PagedResponse<PayoutResponse>>($"/api/admin/payouts?userId={tailor.UserId}&status=Paid");
        Assert.Contains(list!.Items, p => p.PayoutId == waiting.PayoutId);
        Assert.Equal(2, list.Items.Count);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/payouts?status=Lost")).StatusCode);
        var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>($"/api/admin/audit?subjectType=Payout&subjectId={waiting.PayoutId}");
        Assert.Equal([AuditActions.PayoutHeld, AuditActions.PayoutResumed], audit!.Items.Select(e => e.Action).Order());
    }

    [Fact]
    public async Task A_disputed_order_can_be_partly_refunded_and_cancelling_it_returns_the_rest()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, reference) = await PaidOrderAsync(tailor);

        Assert.Equal(HttpStatusCode.Conflict, (await RefundAsync(admin, orderId, 10_000_00)).StatusCode);
        await MoveAsync(customer, orderId, "Disputed", reason: "Wrong fabric used");

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.PostAsJsonAsync(
            $"/api/admin/payments/orders/{orderId}/refunds", new CreateRefundRequest(10_000_00, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await RefundAsync(admin, orderId, Total + 1)).StatusCode);
        var partial = await RefundAsync(admin, orderId, 10_000_00);
        Assert.Equal(HttpStatusCode.Created, partial.StatusCode);
        var first = (await partial.Content.ReadFromJsonAsync<RefundResponse>())!;
        Assert.Equal(("Admin", 10_000_00L, "Queued"), (first.Kind, first.AmountMinor, first.Status));
        var expectedTax = CheckoutCalculator.IncludedTax(10_000_00, Unit.OrderTransitionTests.VatBps);
        Assert.InRange(first.TaxMinor, expectedTax - 1, expectedTax + 1);
        Assert.Contains(await InboxAsync(customer), n => n.Title == "Refund on the way");

        await SweepAsync();
        var sent = Assert.Single(api.Paystack.RefundsFor(reference));
        Assert.Equal(10_000_00, sent.AmountMinor);
        api.Paystack.SetRefundStatus(sent.Id, "processed");
        Assert.Equal(HttpStatusCode.OK,
            (await WebhookAsync(FakePaystack.Event("refund.processed", new { transaction_reference = reference }))).StatusCode);
        Assert.Equal("Processed", Assert.Single((await MoneyAsync(orderId)).Refunds!).Status);

        await MoveAsync(admin, orderId, "Cancelled", reason: "Dispute upheld");
        await SweepAsync();
        var money = await MoneyAsync(orderId);
        Assert.Equal(0, money.EscrowBalanceMinor);
        Assert.Equal(Total, api.Paystack.RefundsFor(reference).Sum(r => r.AmountMinor));
        // Every kobo of tax collected went back with the refunds.
        Assert.Equal(0, money.Ledger.Where(e => e.Account.StartsWith("tax:")).Sum(e => e.AmountMinor));
        Assert.Equal(HttpStatusCode.Conflict, (await RefundAsync(admin, orderId, null)).StatusCode);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId);

        var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>($"/api/admin/audit?subjectType=Refund&subjectId={first.RefundId}");
        Assert.Equal(AuditActions.RefundIssued, Assert.Single(audit!.Items).Action);
    }

    [Fact]
    public async Task A_refund_the_provider_refuses_goes_back_to_escrow_and_can_be_retried()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, reference) = await PaidOrderAsync(tailor);
        await MoveAsync(customer, orderId, "Disputed", reason: "Late");
        var refund = (await (await RefundAsync(admin, orderId, 5_000_00)).Content.ReadFromJsonAsync<RefundResponse>())!;

        await SweepAsync();
        api.Paystack.SetRefundStatus(Assert.Single(api.Paystack.RefundsFor(reference)).Id, "failed");
        await WebhookAsync(FakePaystack.Event("refund.failed", new { transaction = new { reference } }));

        var money = await MoneyAsync(orderId);
        Assert.Equal("Failed", Assert.Single(money.Refunds!).Status);
        Assert.Equal(Total - Tax, money.EscrowBalanceMinor);
        Assert.Contains(await InboxAsync(admin), n => n.Title == "Refund failed" && n.Body.Contains(refund.RefundId));

        var retried = await admin.Http.PostAsJsonAsync($"/api/admin/refunds/{refund.RefundId}/retry", new PayoutActionRequest("Provider fixed"));
        Assert.Equal("Queued", (await retried.Content.ReadFromJsonAsync<RefundResponse>())!.Status);
        await SweepAsync();
        Assert.Equal(2, api.Paystack.RefundsFor(reference).Count);
        Assert.Equal("Pending", Assert.Single((await MoneyAsync(orderId)).Refunds!).Status);
    }

    [Fact]
    public async Task Bank_accounts_are_confirmed_with_the_bank_and_checked_against_the_blacklist()
    {
        var rider = await api.CreateClientAsync(TestRoles.Rider);
        Assert.Equal(HttpStatusCode.NotFound, (await rider.Http.GetAsync("/api/payouts/account")).StatusCode);
        var banks = await rider.Http.GetFromJsonAsync<List<BankResponse>>("/api/payouts/banks");
        Assert.Contains(banks!, b => b.Code == "058");

        Assert.Equal(HttpStatusCode.BadRequest, (await SetBankAsync(rider, "058", "12345")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetBankAsync(rider, "999", NewAccountNumber())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetBankAsync(rider, "058", FakePaystack.UnknownAccount)).StatusCode);

        var blocked = NewAccountNumber();
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        (await admin.Http.PostAsJsonAsync("/api/admin/compliance/blacklist",
            new CreateBlacklistEntryRequest("BankAccount", blocked, "Mule account", null))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await SetBankAsync(rider, "058", blocked)).StatusCode);

        var number = NewAccountNumber();
        var saved = await SetBankAsync(rider, "058", number);
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var account = (await saved.Content.ReadFromJsonAsync<PayoutAccountResponse>())!;
        Assert.Equal(("Guaranty Trust Bank", "ADA OBI", $"******{number[^4..]}"), (account.BankName, account.AccountName, account.AccountNumberMasked));
        Assert.DoesNotContain(number, await (await rider.Http.GetAsync("/api/payouts/account")).Content.ReadAsStringAsync());
        Assert.Contains(await InboxAsync(rider), n => n.Title == "Payout bank account changed" && n.Body.Contains("wasn't you"));

        var security = await admin.Http.GetFromJsonAsync<Modules.Identity.Contracts.UserSecurityOverviewResponse>(
            $"/api/admin/security/users/{rider.UserId}");
        Assert.Contains(security!.RecentEvents, e => e.Type == "PayoutAccountChanged");
    }

    [Fact]
    public async Task Money_paid_for_an_order_cancelled_meanwhile_is_refunded_in_full()
    {
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId) = await AcceptedOrderAsync(tailor);
        var checkout = await StartPaymentAsync(customer, orderId);
        await MoveAsync(customer, orderId, "Cancelled", reason: "Found another tailor");

        api.Paystack.Complete(checkout.Reference);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);

        var refund = Assert.Single((await MoneyAsync(orderId)).Refunds!);
        Assert.Equal(("Cancellation", Total, Tax), (refund.Kind, refund.AmountMinor, refund.TaxMinor));
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId);
        await SweepAsync();
        Assert.Equal(Total, Assert.Single(api.Paystack.RefundsFor(checkout.Reference)).AmountMinor);
        Assert.Equal(0, (await MoneyAsync(orderId)).EscrowBalanceMinor);
    }

    [Fact]
    public async Task Admins_can_change_the_advance_percentage_for_advances_paid_from_then_on()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(70, (await admin.Http.GetFromJsonAsync<TailorAdvanceResponse>("/api/admin/payouts/tailor-advance"))!.Percent);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAdvanceAsync(admin, 101, "Too much")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAdvanceAsync(admin, null, "Missing")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SetAdvanceAsync(admin, 50, " ")).StatusCode);

        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        var changed = await SetAdvanceAsync(admin, 50, "Tailors asked for more on completion");
        try
        {
            Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
            Assert.Equal((50, admin.UserId), (await changed.Content.ReadFromJsonAsync<TailorAdvanceResponse>()) is { } r ? (r.Percent, r.ChangedByUserId) : default);
            await DeliverAsync(tailor, orderId);
        }
        finally
        {
            Assert.Equal(HttpStatusCode.OK, (await SetAdvanceAsync(admin, 70, "Back to the default")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync($"/api/orders/{orderId}/confirm-receipt", null)).StatusCode);
        var half = (long)Math.Round(TailorShare * 0.5m, MidpointRounding.AwayFromZero);
        var payouts = (await MoneyAsync(orderId)).Payouts!;
        Assert.Equal(half, Assert.Single(payouts, p => p.Purpose == "TailorAdvance").AmountMinor);
        Assert.Equal(TailorShare - half, Assert.Single(payouts, p => p.Purpose == "TailorBalance").AmountMinor);

        var audit = await admin.Http.GetFromJsonAsync<PagedResponse<AuditEntryResponse>>("/api/admin/audit?subjectType=Payout&pageSize=50");
        Assert.Contains(audit!.Items, e => e.Action == AuditActions.TailorAdvanceChanged && e.Details!.Contains("70% to 50%"));
    }

    [Fact]
    public async Task Once_the_tailor_has_the_fabric_nobody_can_cancel_and_a_dispute_is_settled_with_a_refund()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, reference) = await PaidOrderAsync(tailor);
        await MoveAsync(tailor, orderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));

        var cancel = await admin.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Cancelled", "Customer changed mind", null));
        Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
        Assert.Contains("can't be cancelled", await cancel.Content.ReadAsStringAsync());

        await MoveAsync(customer, orderId, "Disputed", reason: "Tailor stopped answering");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.Http.PostAsJsonAsync(
            $"/api/orders/{orderId}/transitions", new OrderTransitionRequest("Cancelled", "Dispute upheld", null))).StatusCode);
        Assert.DoesNotContain("Cancelled", (await TimelineAsync(admin, orderId)).NextActions);

        // The admin settles with a partial refund and resumes the work; the advance is never paid twice.
        Assert.Equal(HttpStatusCode.Created, (await RefundAsync(admin, orderId, 5_000_00)).StatusCode);
        await MoveAsync(admin, orderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(9), "Tailor is back");
        await SweepAsync();
        var money = await MoneyAsync(orderId);
        Assert.Equal(Advance, Assert.Single(money.Payouts!).AmountMinor);
        Assert.Equal(5_000_00, Assert.Single(api.Paystack.RefundsFor(reference)).AmountMinor);
        Assert.DoesNotContain((await ReconcileAsync()).Mismatches, m => m.OrderId == orderId);
    }

    private static Task<HttpResponseMessage> SetAdvanceAsync(TestUserClient admin, int? percent, string reason) =>
        admin.Http.PutAsJsonAsync("/api/admin/payouts/tailor-advance", new SetTailorAdvanceRequest(percent, reason));

    [Fact]
    public async Task The_admin_money_screen_totals_escrow_and_lists_refunds_by_order_and_state()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var before = await SummaryAsync(admin);
        var (tailor, _) = await PublishedDesignAsync(api, Price);
        var (customer, orderId, _) = await PaidOrderAsync(tailor);
        var held = (await MoneyAsync(orderId)).EscrowBalanceMinor;

        var paid = await SummaryAsync(admin);
        Assert.Equal(before.EscrowHeldMinor + held, paid.EscrowHeldMinor);
        Assert.Equal(before.OrdersHoldingEscrow + 1, paid.OrdersHoldingEscrow);
        Assert.Equal("NGN", paid.Currency);

        await MoveAsync(customer, orderId, "Disputed", reason: "Seams came apart");
        Assert.Equal(HttpStatusCode.Created, (await RefundAsync(admin, orderId, 5_000_00)).StatusCode);

        var refunded = await SummaryAsync(admin);
        Assert.Equal(paid.RefundsLast30Days + 1, refunded.RefundsLast30Days);
        Assert.Equal(paid.RefundedLast30DaysMinor + 5_000_00, refunded.RefundedLast30DaysMinor);
        Assert.Equal(paid.RefundsInFlight + 1, refunded.RefundsInFlight);

        var forOrder = await admin.Http.GetFromJsonAsync<PagedResponse<RefundResponse>>($"/api/admin/refunds?orderId={orderId}");
        var refund = Assert.Single(forOrder!.Items);
        Assert.Equal((orderId, "Queued", 5_000_00L), (refund.OrderId, refund.Status, refund.AmountMinor));
        var queued = await admin.Http.GetFromJsonAsync<PagedResponse<RefundResponse>>("/api/admin/refunds?status=queued&pageSize=100");
        Assert.Contains(queued!.Items, r => r.RefundId == refund.RefundId);
        Assert.All(queued.Items, r => Assert.Equal("Queued", r.Status));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.Http.GetAsync("/api/admin/refunds?status=Lost")).StatusCode);
    }

    private static async Task<MoneySummaryResponse> SummaryAsync(TestUserClient admin) =>
        (await admin.Http.GetFromJsonAsync<MoneySummaryResponse>("/api/admin/payments/summary"))!;

    private async Task<PayoutResponse> BalancePayoutAsync(string orderId) =>
        Assert.Single((await MoneyAsync(orderId)).Payouts!, p => p.Purpose == "TailorBalance");

    private static string NewAccountNumber() => Random.Shared.NextInt64(1_000_000_000, 9_999_999_999).ToString();

    private static Task<HttpResponseMessage> SetBankAsync(TestUserClient who, string bankCode, string number) =>
        who.Http.PutAsJsonAsync("/api/payouts/account", new SetPayoutAccountRequest(bankCode, number));

    private static async Task<string> BankAsync(TestUserClient who)
    {
        var number = NewAccountNumber();
        var response = await SetBankAsync(who, "058", number);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return number;
    }

    private Task<HttpResponseMessage> RefundAsync(TestUserClient admin, string orderId, long? amount) =>
        admin.Http.PostAsJsonAsync($"/api/admin/payments/orders/{orderId}/refunds", new CreateRefundRequest(amount, "Settling the dispute"));

    private async Task<(TestUserClient Customer, string OrderId)> AcceptedOrderAsync(TestUserClient tailor)
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var order = Unit.OrderTransitionTests.Place("Payout kaftan", Price, false, customer.UserId, tailor.UserId, DateTimeOffset.UtcNow);
        using (var scope = api.Services.CreateScope())
        {
            var orders = scope.ServiceProvider.GetRequiredService<IOrderRepository>();
            orders.Add(order);
            Assert.True(await orders.TrySaveChangesAsync());
        }
        await MoveAsync(tailor, order.Id, "Accepted");
        return (customer, order.Id);
    }

    /// <summary>An order paid through the fake Paystack (rider delivery without trips: it predates map pins).</summary>
    private async Task<(TestUserClient Customer, string OrderId, string Reference)> PaidOrderAsync(TestUserClient tailor)
    {
        var (customer, orderId) = await AcceptedOrderAsync(tailor);
        return (customer, orderId, await PayAsync(customer, orderId));
    }

    private async Task<string> PayAsync(TestUserClient customer, string orderId)
    {
        var checkout = await StartPaymentAsync(customer, orderId);
        api.Paystack.Complete(checkout.Reference);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);
        return checkout.Reference;
    }

    private static async Task<PaymentCheckoutResponse> StartPaymentAsync(TestUserClient customer, string orderId)
    {
        var response = await customer.Http.PostAsync($"/api/orders/{orderId}/payments", null);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PaymentCheckoutResponse>())!;
    }

    private async Task DeliverAsync(TestUserClient tailor, string orderId, bool fromTimeline = false)
    {
        if (!fromTimeline) await MoveAsync(tailor, orderId, "TimelineIssued", DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7));
        foreach (var step in new[] { "Cutting", "Sewing", "FittingQC" }) await MoveAsync(tailor, orderId, step);
        await TestOrders.MarkReadyAsync(api, tailor, orderId);
        using var scope = api.Services.CreateScope();
        var workflow = scope.ServiceProvider.GetRequiredService<IOrderWorkflow>();
        foreach (var step in new[] { "OutForDelivery", "Delivered" })
            Assert.True((await workflow.ApplySystemTransitionAsync(orderId, step)).IsSuccess);
    }

    private static async Task AcceptOfferAsync(TestUserClient rider)
    {
        var offers = await rider.Http.GetFromJsonAsync<List<RiderTripOfferResponse>>("/api/riders/me/offers");
        var accepted = await rider.Http.PostAsync($"/api/riders/me/offers/{Assert.Single(offers!).OfferId}/accept", null);
        Assert.Equal(HttpStatusCode.OK, accepted.StatusCode);
    }

    private async Task SweepAsync(DateTimeOffset? now = null)
    {
        using var scope = api.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PayoutSweep>().RunAsync(now ?? DateTimeOffset.UtcNow);
    }

    private async Task<PayoutFreezeResponse> FreezeAsync(TestUserClient admin, bool frozen, string reason)
    {
        var response = await admin.Http.PutAsJsonAsync("/api/admin/payouts/freeze", new SetPayoutFreezeRequest(frozen, reason));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PayoutFreezeResponse>())!;
    }

    private static async Task MoveAsync(TestUserClient who, string orderId, string to, DateOnly? completionDate = null, string? reason = null)
    {
        var response = await who.Http.PostAsJsonAsync($"/api/orders/{orderId}/transitions", new OrderTransitionRequest(to, reason, completionDate));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{to}: {await response.Content.ReadAsStringAsync()}");
    }

    private Task<HttpResponseMessage> WebhookAsync(byte[] body)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add("x-paystack-signature", FakePaystack.Sign(body));
        return api.CreateAnonymousClient().SendAsync(request);
    }

    private static async Task<OrderTimelineResponse> TimelineAsync(TestUserClient who, string orderId) =>
        (await who.Http.GetFromJsonAsync<OrderTimelineResponse>($"/api/orders/{orderId}/timeline"))!;

    private static async Task<PagedResponse<PayoutResponse>> MineAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<PagedResponse<PayoutResponse>>("/api/payouts/me"))!;

    private static async Task<List<NotificationResponse>> InboxAsync(TestUserClient who) =>
        (await who.Http.GetFromJsonAsync<List<NotificationResponse>>("/api/notifications/me"))!;

    private async Task<OrderMoneyResponse> MoneyAsync(string orderId)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<OrderMoneyResponse>($"/api/admin/payments/orders/{orderId}"))!;
    }

    private async Task<ReconciliationReport> ReconcileAsync()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        return (await admin.Http.GetFromJsonAsync<ReconciliationReport>("/api/admin/payments/reconciliation"))!;
    }
}
