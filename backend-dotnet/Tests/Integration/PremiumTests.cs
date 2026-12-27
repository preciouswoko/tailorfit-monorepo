using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Infrastructure.Persistence;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.BuildingBlocks.Infrastructure.Security;
using TailorFit.Modules.Measurement.Infrastructure;
using TailorFit.Modules.Payments.Contracts;
using TailorFit.Modules.Payments.Domain;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>TailorFit Premium on Paystack plans, its ledger postings, and the monthly scan allowance (T25).</summary>
[Collection(IntegrationCollection.Name)]
public class PremiumTests(TailorFitApiFactory api)
{
    private const long Price = 3_000_00;

    [Fact]
    public async Task A_verified_charge_makes_a_customer_Premium_and_each_renewal_pays_for_another_month()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            var customer = await api.CreateClientAsync(TestRoles.Customer);
            var before = await MineAsync(customer);
            Assert.True(before.Available);
            Assert.False(before.IsPremium);
            Assert.Equal("None", before.Status);
            Assert.Equal(Price, before.PriceMinor);

            var checkout = await CheckoutAsync(customer);
            Assert.Equal(Price, checkout.AmountMinor);
            Assert.StartsWith("https://checkout.paystack.test/", checkout.AuthorizationUrl);
            Assert.NotNull(api.Paystack.Find(checkout.Reference)!.Plan);
            var pending = await MineAsync(customer);
            Assert.Equal("Pending", pending.Status);
            Assert.True(pending.HasPendingCheckout);
            Assert.False(pending.IsPremium);

            api.Paystack.Complete(checkout.Reference);
            var body = FakePaystack.ChargeSuccess(checkout.Reference);
            var results = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => WebhookAsync(body)));
            Assert.All(results, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

            var premium = await MineAsync(customer);
            Assert.True(premium.IsPremium);
            Assert.Equal("Active", premium.Status);
            Assert.True(premium.CanCancel);
            Assert.False(premium.HasPendingCheckout);
            Assert.NotNull(premium.RenewsAtUtc);
            Assert.True(premium.PremiumUntilUtc > DateTimeOffset.UtcNow.AddDays(27));
            var inbox = await customer.Http.GetFromJsonAsync<List<TailorFit.Modules.Notification.Contracts.NotificationResponse>>("/api/notifications/me");
            Assert.Contains(inbox!, n => n.Title == "Welcome to TailorFit Premium");

            // One charge, posted once: clearing debited, subscription revenue credited.
            Assert.Equal(Price, await RevenueForAsync(checkout.Reference));
            var quota = await customer.Http.GetFromJsonAsync<ScanQuotaResponse>("/api/scans/me/quota");
            Assert.True(quota!.IsPremium);
            Assert.Null(quota.Remaining);

            // Already Premium and renewing: no second checkout.
            Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync("/api/subscriptions/me/checkout", null)).StatusCode);

            // Paystack renews next month: a new reference on the same plan and customer.
            var email = await EmailAsync(customer);
            var renewal = api.Paystack.Renew(api.Paystack.SubscriptionFor(email)!.Code);
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(renewal))).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(renewal))).StatusCode);

            var admin = await api.CreateClientAsync(TestRoles.Admin);
            var view = (await admin.Http.GetFromJsonAsync<AdminPremiumSubscriptionResponse>($"/api/admin/subscriptions/{customer.UserId}"))!;
            Assert.Equal(2, view.Charges.Count);
            Assert.Equal(view.Charges[1].PaidThroughUtc.AddMonths(1), view.Charges[0].PaidThroughUtc);
            Assert.Equal("active", view.ProviderStatus);
            Assert.Equal(Price, await RevenueForAsync(renewal));
            Assert.True((await MineAsync(customer)).PremiumUntilUtc > DateTimeOffset.UtcNow.AddDays(57));
        });
    }

    [Fact]
    public async Task Cancelling_turns_renewal_off_but_Premium_lasts_to_the_end_of_the_paid_month()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            var customer = await PremiumCustomerAsync();
            var paidUntil = (await MineAsync(customer)).PremiumUntilUtc!.Value;

            var response = await customer.Http.PostAsync("/api/subscriptions/me/cancel", null);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var cancelled = (await response.Content.ReadFromJsonAsync<PremiumSubscriptionResponse>())!;
            Assert.True(cancelled.IsPremium);
            Assert.Equal("NonRenewing", cancelled.Status);
            Assert.False(cancelled.CanCancel);
            Assert.Null(cancelled.RenewsAtUtc);
            // No grace period once renewal is off: Premium ends with the paid month.
            Assert.True(cancelled.PremiumUntilUtc < paidUntil);
            Assert.Equal("non-renewing", api.Paystack.SubscriptionFor(await EmailAsync(customer))!.Status);

            Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync("/api/subscriptions/me/cancel", null)).StatusCode);
            var link = await customer.Http.GetFromJsonAsync<PremiumManageLinkResponse>("/api/subscriptions/me/manage-link");
            Assert.StartsWith("https://paystack.test/manage/", link!.Url);
        });
    }

    [Fact]
    public async Task Subscribing_again_after_cancelling_follows_the_new_Paystack_subscription()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            var customer = await PremiumCustomerAsync();
            var email = await EmailAsync(customer);
            var oldCode = api.Paystack.SubscriptionFor(email)!.Code;
            Assert.Equal(HttpStatusCode.OK, (await customer.Http.PostAsync("/api/subscriptions/me/cancel", null)).StatusCode);
            Assert.Equal("NonRenewing", (await MineAsync(customer)).Status);

            // Still Premium until the end of the month, but renewal is off: they may subscribe again.
            var again = await CheckoutAsync(customer);
            api.Paystack.Complete(again.Reference);
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(again.Reference))).StatusCode);

            var renewed = await MineAsync(customer);
            Assert.Equal("Active", renewed.Status);
            Assert.True(renewed.CanCancel);
            var admin = await api.CreateClientAsync(TestRoles.Admin);
            var view = (await admin.Http.GetFromJsonAsync<AdminPremiumSubscriptionResponse>($"/api/admin/subscriptions/{customer.UserId}"))!;
            Assert.NotEqual(oldCode, view.ProviderSubscriptionCode);
            Assert.Equal("active", view.ProviderStatus);
            Assert.Equal(2, view.Charges.Count);

            // A late event about the old, cancelled subscription doesn't replace the new one.
            api.Paystack.SetSubscriptionStatus(oldCode, "cancelled");
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.SubscriptionEvent("subscription.disable", oldCode))).StatusCode);
            Assert.True((await MineAsync(customer)).CanCancel);
            Assert.Equal(HttpStatusCode.Conflict, (await customer.Http.PostAsync("/api/subscriptions/me/checkout", null)).StatusCode);
        });
    }

    [Fact]
    public async Task A_paid_checkout_is_never_lost_to_a_newer_one()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            // Paid, then "Upgrade" pressed again before any webhook: the first payment is confirmed instead of replaced.
            var first = await api.CreateClientAsync(TestRoles.Customer);
            var paid = await CheckoutAsync(first);
            api.Paystack.Complete(paid.Reference);
            Assert.Equal(HttpStatusCode.Conflict, (await first.Http.PostAsync("/api/subscriptions/me/checkout", null)).StatusCode);
            Assert.True((await MineAsync(first)).IsPremium);

            // Two checkouts open, the older one paid last: its charge still finds the customer.
            var second = await api.CreateClientAsync(TestRoles.Customer);
            var older = await CheckoutAsync(second);
            await CheckoutAsync(second);
            api.Paystack.Complete(older.Reference);
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(older.Reference))).StatusCode);
            Assert.True((await MineAsync(second)).IsPremium);
            Assert.Equal(Price, await RevenueForAsync(older.Reference));
        });
    }

    [Fact]
    public async Task Admins_get_404_for_the_scan_quota_of_an_unknown_user()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.Http.GetAsync("/api/admin/scan-quota/no-such-user")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await admin.Http.PostAsJsonAsync("/api/admin/scan-quota/no-such-user/grants", new GrantScanQuotaRequest(1, "x"))).StatusCode);
    }

    [Fact]
    public async Task A_missed_webhook_is_caught_by_the_customers_status_check_or_an_admin_sync()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            // The customer comes back from checkout before any webhook arrives.
            var first = await api.CreateClientAsync(TestRoles.Customer);
            var checkout = await CheckoutAsync(first);
            api.Paystack.Complete(checkout.Reference);
            Assert.True((await MineAsync(first)).IsPremium);

            // Support re-syncs a customer whose webhook was lost and who hasn't opened the app.
            var second = await api.CreateClientAsync(TestRoles.Customer);
            var secondCheckout = await CheckoutAsync(second);
            api.Paystack.Complete(secondCheckout.Reference);
            var admin = await api.CreateClientAsync(TestRoles.Admin);
            var synced = await admin.Http.PostAsync($"/api/admin/subscriptions/{second.UserId}/sync", null);
            Assert.Equal(HttpStatusCode.OK, synced.StatusCode);
            var view = (await synced.Content.ReadFromJsonAsync<AdminPremiumSubscriptionResponse>())!;
            Assert.True(view.Subscription.IsPremium);
            Assert.Single(view.Charges);
            Assert.NotNull(view.ProviderSubscriptionCode);

            var audit = await admin.Http.GetFromJsonAsync<AuditPage>($"/api/admin/audit?action={AuditActions.PremiumSubscriptionSynced}&pageSize=50");
            Assert.Contains(audit!.Items, e => e.Details.Contains($"user={second.UserId}"));
            Assert.Equal(HttpStatusCode.NotFound,
                (await admin.Http.PostAsync($"/api/admin/subscriptions/{(await api.CreateClientAsync(TestRoles.Customer)).UserId}/sync", null)).StatusCode);
        });
    }

    [Fact]
    public async Task A_failed_renewal_keeps_Premium_for_a_short_grace_period_and_subscription_events_only_reload_from_Paystack()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            var customer = await PremiumCustomerAsync();
            var code = api.Paystack.SubscriptionFor(await EmailAsync(customer))!.Code;

            api.Paystack.SetSubscriptionStatus(code, "attention");
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.SubscriptionEvent("invoice.payment_failed", code))).StatusCode);
            var admin = await api.CreateClientAsync(TestRoles.Admin);
            var view = (await admin.Http.GetFromJsonAsync<AdminPremiumSubscriptionResponse>($"/api/admin/subscriptions/{customer.UserId}"))!;
            Assert.Equal("attention", view.ProviderStatus);
            Assert.True(view.Subscription.IsPremium);

            api.Paystack.SetSubscriptionStatus(code, "cancelled");
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.SubscriptionEvent("subscription.disable", code))).StatusCode);
            var after = await MineAsync(customer);
            Assert.False(after.CanCancel);
            Assert.Equal("NonRenewing", after.Status);

            // Unknown subscriptions and unsigned events change nothing.
            Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.SubscriptionEvent("subscription.create", "SUB_unknown"))).StatusCode);
            var unsigned = FakePaystack.SubscriptionEvent("subscription.disable", code);
            Assert.Equal(HttpStatusCode.Unauthorized, (await WebhookAsync(unsigned, FakePaystack.Sign("{}"u8.ToArray()))).StatusCode);
        });
    }

    [Fact]
    public async Task Free_users_get_their_monthly_scans_plus_grants_and_failed_scans_are_given_back()
    {
        await WithSettingsAsync(false, Price, 2, async () =>
        {
            var user = await api.CreateClientAsync(TestRoles.Customer);
            await user.GrantBodyScanConsentAsync();

            var first = await ScanAsync(user);
            Assert.Equal(HttpStatusCode.Created, first.StatusCode);
            Assert.Equal(HttpStatusCode.Created, (await ScanAsync(user)).StatusCode);
            var refused = await ScanAsync(user);
            Assert.Equal(HttpStatusCode.PaymentRequired, refused.StatusCode);
            Assert.Contains("Premium", await refused.Content.ReadAsStringAsync());

            var quota = (await user.Http.GetFromJsonAsync<ScanQuotaResponse>("/api/scans/me/quota"))!;
            Assert.False(quota.IsPremium);
            Assert.Equal(2, quota.FreeScansPerMonth);
            Assert.Equal(2, quota.UsedThisMonth);
            Assert.Equal(0, quota.Remaining);
            Assert.True(quota.ResetsAtUtc > DateTimeOffset.UtcNow && quota.ResetsAtUtc.Day == 1);

            // The worker reports the first scan failed: that scan doesn't count.
            var failedScanId = (await first.Content.ReadFromJsonAsync<CreateScanResponse>())!.ScanId;
            Assert.Equal(HttpStatusCode.OK, (await FailScanAsync(failedScanId)).StatusCode);
            Assert.Equal(1, (await user.Http.GetFromJsonAsync<ScanQuotaResponse>("/api/scans/me/quota"))!.Remaining);
            Assert.Equal(HttpStatusCode.Created, (await ScanAsync(user)).StatusCode);
            Assert.Equal(HttpStatusCode.PaymentRequired, (await ScanAsync(user)).StatusCode);

            // Support adds one extra scan for this month.
            var admin = await api.CreateClientAsync(TestRoles.Admin);
            Assert.Equal(HttpStatusCode.BadRequest,
                (await admin.Http.PostAsJsonAsync($"/api/admin/scan-quota/{user.UserId}/grants", new GrantScanQuotaRequest(0, "x"))).StatusCode);
            var granted = await admin.Http.PostAsJsonAsync($"/api/admin/scan-quota/{user.UserId}/grants", new GrantScanQuotaRequest(1, "Ticket 42: paid but locked"));
            Assert.Equal(HttpStatusCode.Created, granted.StatusCode);
            var adminView = (await granted.Content.ReadFromJsonAsync<AdminScanQuotaResponse>())!;
            Assert.Equal(1, adminView.Quota.ExtraScansThisMonth);
            Assert.Equal(1, adminView.Quota.Remaining);
            Assert.Single(adminView.Grants);

            Assert.Equal(HttpStatusCode.Created, (await ScanAsync(user)).StatusCode);
            Assert.Equal(HttpStatusCode.PaymentRequired, (await ScanAsync(user)).StatusCode);

            // Deleting scan data (NDPA) doesn't reset the allowance.
            Assert.Equal(HttpStatusCode.OK, (await user.Http.DeleteAsync("/api/scans/me")).StatusCode);
            Assert.Equal(HttpStatusCode.PaymentRequired, (await ScanAsync(user)).StatusCode);

            var audit = await admin.Http.GetFromJsonAsync<AuditPage>($"/api/admin/audit?action={AuditActions.ScanQuotaGranted}&pageSize=50");
            Assert.Contains(audit!.Items, e => e.Details.Contains($"user={user.UserId}"));

            // Admin sets a recurring per-user monthly scan limit override (e.g. 120 scans/month).
            var limitResp = await admin.Http.PutAsJsonAsync(
                $"/api/admin/scan-quota/{user.UserId}/monthly-limit",
                new SetMonthlyScanLimitRequest(120, "High-volume tester"));
            Assert.Equal(HttpStatusCode.OK, limitResp.StatusCode);
            var limitView = (await limitResp.Content.ReadFromJsonAsync<AdminScanQuotaResponse>())!;
            Assert.Equal(120, limitView.MonthlyLimitOverride);
            Assert.Equal(120, limitView.Quota.FreeScansPerMonth);
            Assert.Equal(118, limitView.Quota.Remaining); // 120 + 1 grant - 3 used = 118

            // Clearing the override restores the default monthly allowance.
            var clearResp = await admin.Http.PutAsJsonAsync(
                $"/api/admin/scan-quota/{user.UserId}/monthly-limit",
                new SetMonthlyScanLimitRequest(null, "Back to default"));
            Assert.Equal(HttpStatusCode.OK, clearResp.StatusCode);
            var clearedView = (await clearResp.Content.ReadFromJsonAsync<AdminScanQuotaResponse>())!;
            Assert.Null(clearedView.MonthlyLimitOverride);
            Assert.Equal(2, clearedView.Quota.FreeScansPerMonth);
        });
    }

    [Fact]
    public async Task Simultaneous_scans_never_take_more_than_the_free_allowance()
    {
        await WithSettingsAsync(false, Price, 2, async () =>
        {
            var user = await api.CreateClientAsync(TestRoles.Customer);
            await user.GrantBodyScanConsentAsync();

            var results = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => ScanAsync(user)));

            Assert.Equal(2, results.Count(r => r.StatusCode == HttpStatusCode.Created));
            Assert.All(results.Where(r => r.StatusCode != HttpStatusCode.Created),
                r => Assert.Contains(r.StatusCode, new[] { HttpStatusCode.PaymentRequired, HttpStatusCode.Conflict }));
        });
    }

    [Fact]
    public async Task Premium_users_scan_without_a_limit()
    {
        await WithSettingsAsync(true, Price, 1, async () =>
        {
            var customer = await PremiumCustomerAsync();
            await customer.GrantBodyScanConsentAsync();
            for (var i = 0; i < 3; i++) Assert.Equal(HttpStatusCode.Created, (await ScanAsync(customer)).StatusCode);
            var quota = (await customer.Http.GetFromJsonAsync<ScanQuotaResponse>("/api/scans/me/quota"))!;
            Assert.Equal(3, quota.UsedThisMonth);
            Assert.Null(quota.Remaining);
        });
    }

    [Fact]
    public async Task Admins_set_the_price_and_a_new_price_gets_a_new_plan_and_Premium_can_be_switched_off()
    {
        await WithSettingsAsync(true, Price, 3, async () =>
        {
            var admin = await api.CreateClientAsync(TestRoles.Admin);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, true, 50, "NGN", 3)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, true, Price, "USD", 3)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(admin, true, Price, "NGN", -1)).StatusCode);

            var customer = await api.CreateClientAsync(TestRoles.Customer);
            await CheckoutAsync(customer);
            var plan = (await admin.Http.GetFromJsonAsync<PremiumSettingsResponse>("/api/admin/premium/settings"))!.ProviderPlanCode;
            Assert.NotNull(plan);

            var saved = await SaveAsync(admin, true, 4_500_00, "NGN", 3);
            Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
            Assert.Null((await saved.Content.ReadFromJsonAsync<PremiumSettingsResponse>())!.ProviderPlanCode);
            var other = await api.CreateClientAsync(TestRoles.Customer);
            var checkout = await CheckoutAsync(other);
            Assert.Equal(4_500_00, checkout.AmountMinor);
            var newPlan = (await admin.Http.GetFromJsonAsync<PremiumSettingsResponse>("/api/admin/premium/settings"))!.ProviderPlanCode;
            Assert.NotEqual(plan, newPlan);
            Assert.Equal(4_500_00, api.Paystack.Plan(newPlan!)!.Value.AmountMinor);

            Assert.Equal(HttpStatusCode.OK, (await SaveAsync(admin, false, 4_500_00, "NGN", 3)).StatusCode);
            var off = await MineAsync(other);
            Assert.False(off.Available);
            Assert.Equal(HttpStatusCode.Conflict, (await other.Http.PostAsync("/api/subscriptions/me/checkout", null)).StatusCode);

            var audit = await admin.Http.GetFromJsonAsync<AuditPage>($"/api/admin/audit?action={AuditActions.PremiumSettingsChanged}&pageSize=50");
            Assert.Contains(audit!.Items, e => e.Details.Contains("price=450000 NGN"));
        });
    }

    private async Task<TestUserClient> PremiumCustomerAsync()
    {
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var checkout = await CheckoutAsync(customer);
        api.Paystack.Complete(checkout.Reference);
        Assert.Equal(HttpStatusCode.OK, (await WebhookAsync(FakePaystack.ChargeSuccess(checkout.Reference))).StatusCode);
        Assert.True((await MineAsync(customer)).IsPremium);
        return customer;
    }

    /// <summary>Premium settings are global: each test sets what it needs and puts the previous values back.</summary>
    private async Task WithSettingsAsync(bool enabled, long price, int freeScans, Func<Task> test)
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var previous = (await admin.Http.GetFromJsonAsync<PremiumSettingsResponse>("/api/admin/premium/settings"))!;
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(admin, enabled, price, "NGN", freeScans)).StatusCode);
        try
        {
            await test();
        }
        finally
        {
            await SaveAsync(admin, previous.Enabled, previous.PriceMinor, previous.Currency, previous.FreeScansPerMonth);
        }
    }

    private static Task<HttpResponseMessage> SaveAsync(TestUserClient admin, bool enabled, long price, string currency, int freeScans) =>
        admin.Http.PutAsJsonAsync("/api/admin/premium/settings", new SavePremiumSettingsRequest(enabled, price, currency, freeScans));

    private static async Task<PremiumSubscriptionResponse> MineAsync(TestUserClient customer) =>
        (await customer.Http.GetFromJsonAsync<PremiumSubscriptionResponse>("/api/subscriptions/me"))!;

    private static async Task<PremiumCheckoutResponse> CheckoutAsync(TestUserClient customer)
    {
        var response = await customer.Http.PostAsync("/api/subscriptions/me/checkout", null);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<PremiumCheckoutResponse>())!;
    }

    private static async Task<string> EmailAsync(TestUserClient user) =>
        (await user.Http.GetFromJsonAsync<UserProfileResponse>("/api/users/me"))!.Email;

    private static Task<HttpResponseMessage> ScanAsync(TestUserClient user) =>
        user.Http.PostAsJsonAsync("/api/scans", new CreateScanRequest(172, null));

    private Task<HttpResponseMessage> FailScanAsync(string scanId)
    {
        var body = JsonSerializer.Serialize(new { scanId, status = "Failed", isEstimate = true, errorMessage = "No person found" });
        var timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/scans/{scanId}/complete")
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json"),
        };
        request.Headers.Add("X-TailorFit-Timestamp", timestamp);
        request.Headers.Add("X-TailorFit-Signature", HmacVerifier.ComputeSignature(timestamp, body, TailorFitApiFactory.WebhookSecret));
        return api.CreateAnonymousClient().SendAsync(request);
    }

    /// <summary>What the ledger credited to subscription revenue for this charge, checking the posting balances.</summary>
    private async Task<long> RevenueForAsync(string reference)
    {
        using var scope = api.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TailorFitDbContext>();
        var transactions = await db.Set<LedgerTransaction>().AsNoTracking().Include(t => t.Entries)
            .Where(t => t.Kind == LedgerTransactionKind.SubscriptionCharged && t.Description.Contains(reference)).ToListAsync();
        var transaction = Assert.Single(transactions);
        Assert.Equal(0, transaction.Entries.Sum(e => e.AmountMinor));
        Assert.Contains(transaction.Entries, e => e.Account == "clearing:paystack" && e.AmountMinor > 0);
        return -transaction.Entries.Single(e => e.Account == LedgerAccounts.SubscriptionRevenue).AmountMinor;
    }

    private Task<HttpResponseMessage> WebhookAsync(byte[] body) => WebhookAsync(body, FakePaystack.Sign(body));

    private Task<HttpResponseMessage> WebhookAsync(byte[] body, string signature)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        request.Content.Headers.ContentType = new("application/json");
        request.Headers.Add("x-paystack-signature", signature);
        return api.CreateAnonymousClient().SendAsync(request);
    }

    private sealed record AuditPage(List<AuditItem> Items);

    private sealed record AuditItem(string Action, string Details);
}
