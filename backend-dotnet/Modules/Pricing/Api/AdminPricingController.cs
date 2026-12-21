using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TailorFit.BuildingBlocks.Api;
using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Pricing.Application;
using TailorFit.Modules.Pricing.Contracts;

namespace TailorFit.Modules.Pricing.Api;

/// <summary>Commission, rider-fee, service-fee, delivery tariffs and tax rules. Admin only; every change is a new or retired rule with who and why.</summary>
[ApiController]
[Authorize(Policy = AdminPolicies.Finance)]
[Route("api/admin/pricing")]
public sealed class AdminPricingController(
    ListPricingRules list,
    CreatePricingRule create,
    RetirePricingRule retire,
    IPricingRules pricing,
    ListTaxRules listTaxes,
    CreateTaxRule createTax,
    RetireTaxRule retireTax,
    ListDeliveryTariffs listTariffs,
    CreateDeliveryTariff createTariff,
    RetireDeliveryTariff retireTariff,
    GetDeliverySettings getDeliverySettings,
    UpdateDeliverySettings updateDeliverySettings,
    GrantFreeTrips grantFreeTrips,
    ListFreeTripGrants listFreeTripGrants,
    RevokeFreeTripGrant revokeFreeTripGrant) : ControllerBase
{
    [HttpGet("free-trips")]
    public async Task<IActionResult> ListFreeTrips(
        [FromQuery] string? customerUserId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await listFreeTripGrants.HandleAsync(customerUserId, new PageRequest(page, pageSize), ct));

    [HttpPost("free-trips")]
    public async Task<IActionResult> GrantFreeTrips([FromBody] GrantFreeTripsRequest request, CancellationToken ct)
    {
        var result = await grantFreeTrips.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Created("/api/admin/pricing/free-trips", result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("free-trips/{grantId}/revoke")]
    public async Task<IActionResult> RevokeFreeTrips(string grantId, [FromBody] RevokeFreeTripGrantRequest request, CancellationToken ct)
    {
        var result = await revokeFreeTripGrant.HandleAsync(User.UserId()!, grantId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("delivery-settings")]
    public async Task<IActionResult> GetDeliverySettings(CancellationToken ct) => Ok(await getDeliverySettings.HandleAsync(ct));

    [HttpPut("delivery-settings")]
    public async Task<IActionResult> UpdateDeliverySettings([FromBody] UpdateDeliverySettingsRequest request, CancellationToken ct)
    {
        var result = await updateDeliverySettings.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("delivery-tariffs")]
    public async Task<IActionResult> ListDeliveryTariffs(
        [FromQuery] string? countryCode, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await listTariffs.HandleAsync(countryCode, new PageRequest(page, pageSize), ct));

    [HttpPost("delivery-tariffs")]
    public async Task<IActionResult> CreateDeliveryTariff([FromBody] CreateDeliveryTariffRequest request, CancellationToken ct)
    {
        var result = await createTariff.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/admin/pricing/delivery-tariffs?countryCode={result.Value!.CountryCode}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPost("delivery-tariffs/{tariffId}/retire")]
    public async Task<IActionResult> RetireDeliveryTariff(string tariffId, [FromBody] RetireDeliveryTariffRequest request, CancellationToken ct)
    {
        var result = await retireTariff.HandleAsync(User.UserId()!, tariffId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("tax-rules")]
    public async Task<IActionResult> ListTaxRules([FromQuery] string? countryCode, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct) =>
        Ok(await listTaxes.HandleAsync(countryCode, new PageRequest(page, pageSize), ct));

    [HttpPost("tax-rules")]
    public async Task<IActionResult> CreateTaxRule([FromBody] CreateTaxRuleRequest request, CancellationToken ct)
    {
        var result = await createTax.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/admin/pricing/tax-rules?countryCode={result.Value!.CountryCode}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPost("tax-rules/{taxRuleId}/retire")]
    public async Task<IActionResult> RetireTaxRule(string taxRuleId, [FromBody] RetireTaxRuleRequest request, CancellationToken ct)
    {
        var result = await retireTax.HandleAsync(User.UserId()!, taxRuleId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpGet("rules")]
    public async Task<IActionResult> List(
        [FromQuery] string? scope, [FromQuery] string? subjectUserId, [FromQuery] int? page, [FromQuery] int? pageSize, CancellationToken ct)
    {
        var result = await list.HandleAsync(scope, subjectUserId, new PageRequest(page, pageSize), ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    [HttpPost("rules")]
    public async Task<IActionResult> Create([FromBody] CreatePricingRuleRequest request, CancellationToken ct)
    {
        var result = await create.HandleAsync(User.UserId()!, request, ct);
        return result.IsSuccess
            ? Created($"/api/admin/pricing/rules?subjectUserId={result.Value!.SubjectUserId}", result.Value)
            : result.Error!.ToActionResult();
    }

    [HttpPost("rules/{ruleId}/retire")]
    public async Task<IActionResult> Retire(string ruleId, [FromBody] RetirePricingRuleRequest request, CancellationToken ct)
    {
        var result = await retire.HandleAsync(User.UserId()!, ruleId, request, ct);
        return result.IsSuccess ? Ok(result.Value) : result.Error!.ToActionResult();
    }

    /// <summary>Preview what an order between these users would be priced with.</summary>
    [HttpGet("resolve")]
    public async Task<IActionResult> Resolve(
        [FromQuery] string customerUserId, [FromQuery] string tailorUserId, [FromQuery] string? riderUserId,
        [FromQuery] DateTimeOffset? at, CancellationToken ct) =>
        Ok(await pricing.ResolveAsync(customerUserId, tailorUserId, riderUserId, at, ct));
}
