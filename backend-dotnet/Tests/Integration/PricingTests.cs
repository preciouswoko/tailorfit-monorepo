using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Pricing.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// T15a: commission and rider-fee rules. Tests never add a global rule that applies now, because the database is
/// shared across tests; global changes are tested far in the future.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class PricingTests(TailorFitApiFactory api)
{
    private const long DefaultRiderFeeKobo = 2000 * 100;

    [Fact]
    public async Task The_default_is_80_percent_to_the_tailor_and_90_percent_of_the_delivery_fee_to_the_rider()
    {
        var (admin, customer, tailor, _) = await PartiesAsync();

        var snapshot = await ResolveAsync(admin, customer.UserId, tailor.UserId);

        Assert.Equal(2000, snapshot.CommissionBps);
        Assert.Equal(8000, snapshot.TailorShareBps);
        Assert.Equal(DefaultRiderFeeKobo, snapshot.RiderFeePerLegMinor);
        Assert.Equal(1000, snapshot.RiderCommissionBps);
        Assert.Equal(9000, snapshot.RiderShareBps);
        Assert.Equal("NGN", snapshot.Currency);
    }

    [Fact]
    public async Task The_most_specific_rule_wins_for_each_value()
    {
        var (admin, customer, tailor, rider) = await PartiesAsync();
        var otherTailor = await api.CreateClientAsync(TestRoles.Tailor);

        await CreateAsync(admin, new CreatePricingRuleRequest("Tailor", tailor.UserId, 1500, null, null, null, "Founding tailor rate"));
        await CreateAsync(admin, new CreatePricingRuleRequest("Rider", rider.UserId, null, 300_000, 500, null, "Long-distance zone"));
        var tailorOnly = await ResolveAsync(admin, customer.UserId, tailor.UserId, rider.UserId);
        var someoneElse = await ResolveAsync(admin, customer.UserId, otherTailor.UserId);
        await CreateAsync(admin, new CreatePricingRuleRequest("Customer", customer.UserId, 1000, 0, null, null, "Launch promotion"));
        var withCustomer = await ResolveAsync(admin, customer.UserId, tailor.UserId, rider.UserId);

        Assert.Equal(1500, tailorOnly.CommissionBps);
        Assert.Equal(300_000, tailorOnly.RiderFeePerLegMinor);
        Assert.Equal(500, tailorOnly.RiderCommissionBps);
        Assert.Equal(1000, someoneElse.RiderCommissionBps);
        Assert.Equal(2000, someoneElse.CommissionBps);
        Assert.Equal(DefaultRiderFeeKobo, someoneElse.RiderFeePerLegMinor);
        Assert.Equal(1000, withCustomer.CommissionBps);
        Assert.Equal(9000, withCustomer.TailorShareBps);
        Assert.Equal(0, withCustomer.RiderFeePerLegMinor);
    }

    [Fact]
    public async Task Rules_apply_from_their_start_date_and_stop_when_retired()
    {
        var (admin, customer, tailor, _) = await PartiesAsync();
        var start = DateTimeOffset.UtcNow.AddDays(7);

        var future = await CreateAsync(admin, new CreatePricingRuleRequest("Tailor", tailor.UserId, 1200, null, null, start, "From next week"));
        var now = await ResolveAsync(admin, customer.UserId, tailor.UserId);
        var later = await ResolveAsync(admin, customer.UserId, tailor.UserId, at: start.AddHours(1));
        var current = await CreateAsync(admin, new CreatePricingRuleRequest("Tailor", tailor.UserId, 1800, null, null, null, "Interim rate"));
        var retire = await admin.Http.PostAsJsonAsync($"/api/admin/pricing/rules/{current.RuleId}/retire", new RetirePricingRuleRequest("Interim rate ended"));
        var retireAgain = await admin.Http.PostAsJsonAsync($"/api/admin/pricing/rules/{current.RuleId}/retire", new RetirePricingRuleRequest("again"));
        var afterRetire = await ResolveAsync(admin, customer.UserId, tailor.UserId);
        var history = await admin.Http.GetFromJsonAsync<PagedResponse<PricingRuleResponse>>($"/api/admin/pricing/rules?subjectUserId={tailor.UserId}");

        Assert.Equal(2000, now.CommissionBps);
        Assert.Equal(1200, later.CommissionBps);
        Assert.Equal(future.RuleId, later.CommissionRuleId);
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, retireAgain.StatusCode);
        Assert.Equal(2000, afterRetire.CommissionBps);
        var retired = Assert.Single(history!.Items, r => r.RuleId == current.RuleId);
        Assert.Equal(admin.UserId, retired.CreatedByUserId);
        Assert.Equal(admin.UserId, retired.RetiredByUserId);
        Assert.Equal("Interim rate ended", retired.RetiredReason);
        Assert.Equal(2, history.Total);
    }

    [Fact]
    public async Task A_new_global_rule_changes_the_default_from_its_start_date()
    {
        var (admin, customer, tailor, _) = await PartiesAsync();
        var farFuture = new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero);

        var global = await CreateAsync(admin, new CreatePricingRuleRequest("Global", null, 2500, null, null, farFuture, "Test of a future global change"));
        var before = await ResolveAsync(admin, customer.UserId, tailor.UserId, at: farFuture.AddDays(-1));
        var after = await ResolveAsync(admin, customer.UserId, tailor.UserId, at: farFuture.AddDays(1));
        var retireGlobal = await admin.Http.PostAsJsonAsync($"/api/admin/pricing/rules/{global.RuleId}/retire", new RetirePricingRuleRequest("no"));

        Assert.Equal(2000, before.CommissionBps);
        Assert.Equal(2500, after.CommissionBps);
        Assert.Equal(DefaultRiderFeeKobo, after.RiderFeePerLegMinor);
        Assert.Equal(HttpStatusCode.Conflict, retireGlobal.StatusCode);
    }

    [Theory]
    [InlineData("wrong-role")]
    [InlineData("unknown-user")]
    [InlineData("backdated")]
    [InlineData("tailor-fee")]
    [InlineData("too-high")]
    [InlineData("no-reason")]
    [InlineData("nothing-set")]
    [InlineData("global-with-subject")]
    [InlineData("customer-rider-commission")]
    [InlineData("rider-commission-too-high")]
    public async Task Invalid_rules_are_rejected(string problem)
    {
        var (admin, customer, tailor, _) = await PartiesAsync();
        var request = problem switch
        {
            "wrong-role" => new CreatePricingRuleRequest("Tailor", customer.UserId, 1500, null, null, null, "r"),
            "unknown-user" => new CreatePricingRuleRequest("Customer", "USR-NOPE", 1500, null, null, null, "r"),
            "backdated" => new CreatePricingRuleRequest("Tailor", tailor.UserId, 1500, null, null, DateTimeOffset.UtcNow.AddDays(-1), "r"),
            "tailor-fee" => new CreatePricingRuleRequest("Tailor", tailor.UserId, null, 100, null, null, "r"),
            "too-high" => new CreatePricingRuleRequest("Tailor", tailor.UserId, 10_001, null, null, null, "r"),
            "no-reason" => new CreatePricingRuleRequest("Tailor", tailor.UserId, 1500, null, null, null, " "),
            "nothing-set" => new CreatePricingRuleRequest("Customer", customer.UserId, null, null, null, null, "r"),
            "customer-rider-commission" => new CreatePricingRuleRequest("Customer", customer.UserId, null, null, 500, null, "r"),
            "rider-commission-too-high" => new CreatePricingRuleRequest("Global", null, null, null, 10_001, DateTimeOffset.UtcNow.AddYears(50), "r"),
            _ => new CreatePricingRuleRequest("Global", tailor.UserId, 1500, null, null, null, "r"),
        };

        var response = await admin.Http.PostAsJsonAsync("/api/admin/pricing/rules", request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private async Task<(TestUserClient Admin, TestUserClient Customer, TestUserClient Tailor, TestUserClient Rider)> PartiesAsync() => (
        await api.CreateClientAsync(TestRoles.Admin),
        await api.CreateClientAsync(TestRoles.Customer),
        await api.CreateClientAsync(TestRoles.Tailor),
        await api.CreateClientAsync(TestRoles.Rider));

    private static async Task<PricingRuleResponse> CreateAsync(TestUserClient admin, CreatePricingRuleRequest request)
    {
        var response = await admin.Http.PostAsJsonAsync("/api/admin/pricing/rules", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PricingRuleResponse>())!;
    }

    private static async Task<PricingSnapshot> ResolveAsync(
        TestUserClient admin, string customerId, string tailorId, string? riderId = null, DateTimeOffset? at = null)
    {
        var url = $"/api/admin/pricing/resolve?customerUserId={customerId}&tailorUserId={tailorId}";
        if (riderId is not null) url += $"&riderUserId={riderId}";
        if (at is { } moment) url += $"&at={Uri.EscapeDataString(moment.ToString("O"))}";
        return (await admin.Http.GetFromJsonAsync<PricingSnapshot>(url))!;
    }
}
