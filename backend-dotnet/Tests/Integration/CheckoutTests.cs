using System.Net;
using System.Net.Http.Json;
using TailorFit.Api.Tests.Integration.Infrastructure;
using TailorFit.Modules.Measurement.Contracts;
using TailorFit.Modules.Orders.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using Xunit;

namespace TailorFit.Api.Tests.Integration;

/// <summary>
/// The customer's checkout (T16): tax-inclusive prices with the VAT inside them, delivery trips, service fees, per-country
/// tax rules, and the snapshot that later rule changes never touch.
/// </summary>
[Collection(IntegrationCollection.Name)]
public class CheckoutTests(TailorFitApiFactory api)
{
    // Seeded global tariff over the fake 12 km route: ₦500 + 12 × ₦150 per trip, plus the ₦2,000 extras buffer.
    private const long DefaultDeliveryFee = 2_300_00;
    private const long Extras = 2_000_00;

    private static OrderAddressDto Address(string country = "NG", string line = "12 Admiralty Way") =>
        new(line, "Lekki", null, country, null, "+2348012345678", null, 6.4474, 3.4720);

    [Fact]
    public async Task Checkout_shows_garment_delivery_and_the_nigerian_vat_inside_them()
    {
        var (_, design) = await PublishedDesignAsync(75_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var request = new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), Address(), null, null);

        var quote = await QuoteAsync(customer, request);
        Assert.Equal(75_000_00 + DefaultDeliveryFee + Extras, quote.TotalMinor);
        Assert.Equal(["Garment", "Delivery", "DeliveryExtras"], quote.Lines.Select(l => l.Kind));
        Assert.Equal(523_256, quote.Lines[0].TaxMinor);
        Assert.Equal(16_047, quote.Lines[1].TaxMinor);   // 230,000 × 750 ÷ 10,750 = 16,046.51
        Assert.Equal(0, quote.Lines[2].TaxMinor);        // the refundable buffer is a deposit, never taxed
        Assert.Equal(539_303, quote.TaxMinor);
        Assert.Equal(new OrderTaxResponse("VAT", "NG", 750), quote.Tax);
        Assert.Equal(1, quote.DeliveryLegs);

        var placed = await PlaceAsync(customer, request);
        Assert.Equivalent(quote, placed.Charges, strict: true);
        Assert.Equal(75_000_00, placed.PriceMinor);
    }

    [Fact]
    public async Task Fabric_pickup_adds_a_second_delivery_leg()
    {
        var (_, design) = await PublishedDesignAsync(40_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);

        var placed = await PlaceAsync(customer,
            new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), Address(), Address(line: "Fabric market"), null));

        Assert.Equal(2, placed.Charges!.DeliveryLegs);
        Assert.Equal(2 * DefaultDeliveryFee, placed.Charges.Lines.Single(l => l.Kind == "Delivery").AmountMinor);
        Assert.Equal(40_000_00 + 2 * DefaultDeliveryFee + Extras, placed.Charges.TotalMinor);
        Assert.Equal(["MaterialPickup", "Delivery"], placed.Charges.Delivery!.Trips.Select(t => t.Kind));
    }

    [Fact]
    public async Task Tax_follows_the_delivery_country_and_a_new_rate_never_changes_a_placed_order()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(50_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var versionId = await MeasurementVersionAsync(customer);

        // No rule for Kenya yet: no tax.
        var untaxed = await QuoteAsync(customer, new PlaceOrderRequest(design.DesignId, versionId, Address("KE"), null, null));
        Assert.Equal(0, untaxed.TaxMinor);
        Assert.Null(untaxed.Tax);

        var kenya = await CreateTaxRuleAsync(admin, new CreateTaxRuleRequest("ke", "VAT", 1_600, true, false, true, null, "Kenya VAT 16%"));
        Assert.Equal("KE", kenya.CountryCode);
        var placed = await PlaceAsync(customer, new PlaceOrderRequest(design.DesignId, versionId, Address("KE"), null, null));
        Assert.Equal(689_655, placed.Charges!.Lines.Single(l => l.Kind == "Garment").TaxMinor);   // 5,000,000 × 1,600 ÷ 11,600
        Assert.Equal(0, placed.Charges.Lines.Single(l => l.Kind == "Delivery").TaxMinor);         // delivery exempt in this rule
        Assert.Equal(new OrderTaxResponse("VAT", "KE", 1_600), placed.Charges.Tax);

        await CreateTaxRuleAsync(admin, new CreateTaxRuleRequest("KE", "VAT", 0, true, true, true, null, "Rate change"));
        Assert.Equal(0, (await QuoteAsync(customer, new PlaceOrderRequest(design.DesignId, versionId, Address("KE"), null, null))).TaxMinor);
        var later = await customer.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Equivalent(placed.Charges, later!.Charges, strict: true);

        var list = await admin.Http.GetFromJsonAsync<TailorFit.BuildingBlocks.Application.PagedResponse<TaxRuleResponse>>("/api/admin/pricing/tax-rules?countryCode=KE");
        Assert.Equal(2, list!.Total);
        var retire = await admin.Http.PostAsJsonAsync($"/api/admin/pricing/tax-rules/{kenya.TaxRuleId}/retire", new RetireTaxRuleRequest("Replaced"));
        Assert.Equal(HttpStatusCode.OK, retire.StatusCode);
    }

    [Fact]
    public async Task A_service_fee_set_for_one_customer_shows_as_its_own_line()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var (_, design) = await PublishedDesignAsync(60_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var other = await api.CreateClientAsync(TestRoles.Customer);

        var rule = await admin.Http.PostAsJsonAsync("/api/admin/pricing/rules",
            new CreatePricingRuleRequest("Customer", customer.UserId, null, null, null, null, "Service fee pilot", 250));
        Assert.Equal(HttpStatusCode.Created, rule.StatusCode);

        var mine = await QuoteAsync(customer, new PlaceOrderRequest(design.DesignId, null, Address(), null, null));
        var fee = mine.Lines.Single(l => l.Kind == "ServiceFee");
        Assert.Equal(1_500_00, fee.AmountMinor);
        Assert.Equal(10_465, fee.TaxMinor);   // 150,000 × 750 ÷ 10,750 = 10,465.12
        Assert.Equal(60_000_00 + DefaultDeliveryFee + 1_500_00 + Extras, mine.TotalMinor);

        var theirs = await QuoteAsync(other, new PlaceOrderRequest(design.DesignId, null, Address(), null, null));
        Assert.DoesNotContain(theirs.Lines, l => l.Kind == "ServiceFee");
    }

    [Fact]
    public async Task Bad_tax_rules_are_refused_and_tailors_and_riders_never_see_the_charges()
    {
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        var bad = await admin.Http.PostAsJsonAsync("/api/admin/pricing/tax-rules", new CreateTaxRuleRequest("Nigeria", "VAT", 750, true, true, true, null, "x"));
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        var past = await admin.Http.PostAsJsonAsync("/api/admin/pricing/tax-rules",
            new CreateTaxRuleRequest("NG", "VAT", 750, true, true, true, DateTimeOffset.UtcNow.AddDays(-1), "x"));
        Assert.Equal(HttpStatusCode.BadRequest, past.StatusCode);

        var (tailor, design) = await PublishedDesignAsync(30_000_00);
        var customer = await api.CreateClientAsync(TestRoles.Customer);
        var placed = await PlaceAsync(customer, new PlaceOrderRequest(design.DesignId, await MeasurementVersionAsync(customer), Address(), null, null));

        var asTailor = await tailor.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.Null(asTailor!.Charges);
        var asAdmin = await admin.Http.GetFromJsonAsync<OrderDetailResponse>($"/api/orders/{placed.OrderId}");
        Assert.NotNull(asAdmin!.Charges);
    }

    private static async Task<OrderChargesResponse> QuoteAsync(TestUserClient customer, PlaceOrderRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/orders/quote", request);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderChargesResponse>())!;
    }

    private static async Task<OrderDetailResponse> PlaceAsync(TestUserClient customer, PlaceOrderRequest request)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/orders", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<OrderDetailResponse>())!;
    }

    private static async Task<TaxRuleResponse> CreateTaxRuleAsync(TestUserClient admin, CreateTaxRuleRequest request)
    {
        var response = await admin.Http.PostAsJsonAsync("/api/admin/pricing/tax-rules", request);
        Assert.True(response.StatusCode == HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<TaxRuleResponse>())!;
    }

    private Task<(TestUserClient Tailor, DesignResponse Design)> PublishedDesignAsync(long priceMinor) => PublishedDesignAsync(api, priceMinor);

    /// <summary>A Verified tailor at (6.45, 3.39) in Lagos with one published design.</summary>
    internal static async Task<(TestUserClient Tailor, DesignResponse Design)> PublishedDesignAsync(TailorFitApiFactory api, long priceMinor)
    {
        var tailor = await api.CreateClientAsync(TestRoles.Tailor);
        var saved = await tailor.Http.PutAsJsonAsync("/api/tailors/me", new SaveTailorProfileRequest(
            "Checkout Atelier", "Bespoke wear.", new TailorAddressDto("3 Marina", $"City{Guid.NewGuid():N}"[..20], "Lagos", "NG", "101001"), 6.45, 3.39, "Standard", 7));
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var profile = await tailor.Http.GetFromJsonAsync<TailorProfileResponse>("/api/tailors/me");
        foreach (var type in new[] { "GovernmentId", "Portfolio" })
        {
            var kyc = await tailor.Http.PostAsJsonAsync("/api/tailors/me/kyc-documents", new KycUploadRequest(type, "application/pdf"));
            api.Storage.CompleteUpload((await kyc.Content.ReadFromJsonAsync<KycUploadResponse>())!.UploadUrl);
        }
        Assert.Equal(HttpStatusCode.OK, (await tailor.Http.PostAsync("/api/tailors/me/kyc/submit", null)).StatusCode);
        var admin = await api.CreateClientAsync(TestRoles.Admin);
        Assert.Equal(HttpStatusCode.OK, (await admin.Http.PostAsync($"/api/admin/tailors/{profile!.TailorId}/verify", null)).StatusCode);

        var created = await tailor.Http.PostAsJsonAsync("/api/tailors/me/designs", new SaveDesignRequest("Kaftan", "Two-piece.", "Kaftan", priceMinor, 7, true));
        var design = (await created.Content.ReadFromJsonAsync<DesignResponse>())!;
        var photo = await tailor.Http.PostAsJsonAsync($"/api/tailors/me/designs/{design.DesignId}/photos", new PhotoUploadRequest("image/jpeg"));
        api.Storage.CompleteUpload((await photo.Content.ReadFromJsonAsync<PhotoUploadResponse>())!.UploadUrl);
        var published = await tailor.Http.PostAsync($"/api/tailors/me/designs/{design.DesignId}/publish", null);
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        return (tailor, (await published.Content.ReadFromJsonAsync<DesignResponse>())!);
    }

    internal static async Task<string> MeasurementVersionAsync(TestUserClient customer)
    {
        var response = await customer.Http.PostAsJsonAsync("/api/measurements/sets",
            new CreateMeasurementSetRequest("Me", new MeasurementValuesDto(ChestCm: 96.5, WaistCm: 82, HipsCm: 98, HeightCm: 178)));
        return (await response.Content.ReadFromJsonAsync<MeasurementSetResponse>())!.Current.VersionId;
    }
}
