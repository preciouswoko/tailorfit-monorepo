using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Identity.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Application;

public interface IPricingRuleRepository
{
    Task<(IReadOnlyList<PricingRule> Items, int Total)> ListAsync(PricingScope? scope, string? subjectUserId, PageRequest page, CancellationToken ct = default);

    Task<PricingRule?> FindAsync(string ruleId, CancellationToken ct = default);

    /// <summary>Every global rule plus every override for the given users (read-only).</summary>
    Task<IReadOnlyList<PricingRule>> ListRelevantAsync(PricingParties parties, CancellationToken ct = default);

    Task<bool> AnyGlobalAsync(CancellationToken ct = default);

    void Add(PricingRule rule);

    Task SaveChangesAsync(CancellationToken ct = default);
}

/// <summary>Values used when the database has no global rule yet (first start). Rider fee comes from configuration.</summary>
public sealed record PricingDefaults(int CommissionBps, long RiderFeePerLegMinor, int RiderCommissionBps);

internal static class PricingMapper
{
    public static PricingRuleResponse ToResponse(this PricingRule r) => new(
        r.Id, r.Scope.ToString(), r.SubjectUserId, r.CommissionBps, r.RiderFeePerLegMinor, r.RiderCommissionBps, r.Currency, r.EffectiveFromUtc,
        r.Reason, r.CreatedByUserId, r.CreatedAtUtc, r.RetiredAtUtc, r.RetiredByUserId, r.RetiredReason, r.CustomerServiceFeeBps);

    public static bool TryParseScope(string? value, out PricingScope scope)
    {
        scope = default;
        var name = Enum.GetNames<PricingScope>().FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out scope);
    }

    public static string ScopeNames => string.Join(", ", Enum.GetNames<PricingScope>());
}

public sealed class ListPricingRules(IPricingRuleRepository rules)
{
    public async Task<Result<PagedResponse<PricingRuleResponse>>> HandleAsync(
        string? scope, string? subjectUserId, PageRequest page, CancellationToken ct = default)
    {
        PricingScope? filter = null;
        if (scope is not null)
        {
            if (!PricingMapper.TryParseScope(scope, out var parsed)) return Error.Validation($"scope must be one of {PricingMapper.ScopeNames}.");
            filter = parsed;
        }

        var (items, total) = await rules.ListAsync(filter, string.IsNullOrWhiteSpace(subjectUserId) ? null : subjectUserId.Trim(), page, ct);
        return new PagedResponse<PricingRuleResponse>(items.Select(r => r.ToResponse()).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Adds a rule. Overrides must name an existing user whose role matches the scope.</summary>
public sealed class CreatePricingRule(IPricingRuleRepository rules, IUserDirectory users, IAuditLog audit, TimeProvider clock)
{
    /// <summary>Allows for clock differences between the admin's device and the server.</summary>
    private static readonly TimeSpan BackdateTolerance = TimeSpan.FromMinutes(1);

    public async Task<Result<PricingRuleResponse>> HandleAsync(string adminUserId, CreatePricingRuleRequest request, CancellationToken ct = default)
    {
        if (!PricingMapper.TryParseScope(request.Scope, out var scope))
            return Error.Validation($"scope must be one of {PricingMapper.ScopeNames}.");

        var now = clock.GetUtcNow();
        var effectiveFrom = request.EffectiveFromUtc ?? now;
        if (effectiveFrom < now - BackdateTolerance)
            return Error.Validation("effectiveFromUtc can't be in the past; past orders keep the values they were priced with.");

        var subject = string.IsNullOrWhiteSpace(request.SubjectUserId) ? null : request.SubjectUserId.Trim();
        var draft = new PricingRuleDraft(
            scope, subject, request.CommissionBps, request.RiderFeePerLegMinor, request.RiderCommissionBps, effectiveFrom, request.Reason ?? string.Empty,
            request.CustomerServiceFeeBps);
        var problem = draft.Validate();
        if (problem is not null) return Error.Validation(problem);

        if (subject is not null && await users.GetRoleAsync(subject, ct) != scope.ToString())
            return Error.Validation($"subjectUserId must be an existing {scope}.");

        var rule = PricingRule.Create(draft, adminUserId, now);
        rules.Add(rule);
        await rules.SaveChangesAsync(ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.PricingRuleCreated,
            AuditSubjectTypes.PricingRule,
            rule.Id,
            $"scope={rule.Scope}; subject={rule.SubjectUserId ?? "global"}; commissionBps={rule.CommissionBps}; " +
            $"riderFeePerLegMinor={rule.RiderFeePerLegMinor}; riderCommissionBps={rule.RiderCommissionBps}; " +
            $"customerServiceFeeBps={rule.CustomerServiceFeeBps}; reason={rule.Reason}",
            ct);
        return rule.ToResponse();
    }
}

public sealed class RetirePricingRule(IPricingRuleRepository rules, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<PricingRuleResponse>> HandleAsync(string adminUserId, string ruleId, RetirePricingRuleRequest request, CancellationToken ct = default)
    {
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");

        var rule = await rules.FindAsync(ruleId, ct);
        if (rule is null) return Error.NotFound();
        if (rule.Scope == PricingScope.Global) return Error.Conflict("Global rules can't be retired; add a newer global rule instead.");
        if (rule.IsRetired) return Error.Conflict("Rule is already retired.");

        rule.Retire(adminUserId, request.Reason, clock.GetUtcNow());
        await rules.SaveChangesAsync(ct);

        await audit.RecordAsync(
            adminUserId, AuditActions.PricingRuleRetired, AuditSubjectTypes.PricingRule, rule.Id, $"reason: {request.Reason}", ct);
        return rule.ToResponse();
    }
}

/// <summary>Resolves the values for an order; also backs the admin preview endpoint.</summary>
public sealed class PricingResolution(
    IPricingRuleRepository rules, ITaxRuleRepository taxes, IDeliveryTariffRepository tariffs, IDeliverySettingsRepository settings,
    FreeTripAllowance freeTrips, VoucherLookup vouchers, TimeProvider clock) : IPricingRules
{
    public async Task<Result<CheckoutQuote>> QuoteAsync(CheckoutQuoteRequest request, CancellationToken ct = default)
    {
        var moment = request.At ?? clock.GetUtcNow();
        var (pricing, resolved) = await ResolveRulesAsync(request.CustomerUserId, request.TailorUserId, null, moment, ct);
        var country = request.CountryCode.Trim().ToUpperInvariant();

        DeliveryQuote? delivery = null;
        if (request.Delivery is { } wanted)
        {
            var priced = await QuoteDeliveryAsync(wanted, country, request.Currency, resolved.RiderFee, request.CustomerUserId, moment, ct);
            if (!priced.IsSuccess) return priced.Error!;
            delivery = priced.Value;
        }

        var tax = TaxRule.Resolve(await taxes.ListForCountryAsync(country, ct), country, moment);
        var totals = CheckoutCalculator.Calculate(
            request.GarmentMinor, delivery?.TotalMinor ?? 0, pricing.ServiceFeeBps, tax, delivery?.ExtrasBufferMinor ?? 0);

        AppliedVoucher? applied = null;
        if (!string.IsNullOrWhiteSpace(request.VoucherCode))
        {
            var discount = await ApplyVoucherAsync(request, totals, pricing.TailorShareBps, moment, ct);
            if (!discount.IsSuccess) return discount.Error!;
            var (voucher, discountMinor) = discount.Value!;
            totals = CheckoutCalculator.WithDiscount(totals, discountMinor, tax);
            applied = new AppliedVoucher(voucher.Id, voucher.Code, discountMinor, -totals.Lines[^1].TaxMinor, voucher.TailorUserId is not null);
        }

        return new CheckoutQuote(
            pricing,
            totals.Lines.Select(l => new ChargeLine(l.Kind.ToString(), l.AmountMinor, l.TaxMinor)).ToList(),
            totals.TotalMinor,
            totals.TaxMinor,
            request.Currency,
            tax is null ? null : new AppliedTax(tax.Id, tax.Name, tax.CountryCode, tax.RateBps),
            delivery,
            applied);
    }

    private sealed record VoucherApplication(Voucher Voucher, long DiscountMinor);

    private async Task<Result<VoucherApplication>> ApplyVoucherAsync(
        CheckoutQuoteRequest request, CheckoutTotals totals, int tailorShareBps, DateTimeOffset moment, CancellationToken ct)
    {
        var found = await vouchers.FindUsableAsync(request.CustomerUserId, request.VoucherCode, moment, ct);
        if (!found.IsSuccess) return found.Error!;
        var voucher = found.Value!;
        if (!voucher.WorksWith(request.TailorUserId)) return Error.Validation(VoucherMessages.OtherTailor);
        if (voucher.Currency != request.Currency) return Error.Validation(VoucherMessages.NothingOff);
        if (request.GarmentMinor < voucher.MinOrderMinor)
            return Error.Validation($"This voucher works on designs from ₦{voucher.MinOrderMinor / 100m:#,0.##}.");
        var discount = VoucherDiscount.Calculate(voucher, totals, tailorShareBps);
        return discount <= 0 ? Error.Validation(VoucherMessages.NothingOff) : new VoucherApplication(voucher, discount);
    }

    public async Task<PricingSnapshot> ResolveAsync(
        string customerUserId, string tailorUserId, string? riderUserId = null, DateTimeOffset? at = null, CancellationToken ct = default) =>
        (await ResolveRulesAsync(customerUserId, tailorUserId, riderUserId, at ?? clock.GetUtcNow(), ct)).Snapshot;

    /// <summary>
    /// Prices each trip from the tariff for the place, or at the fixed per-trip fee of a customer override. Express
    /// applies to the garment delivery only; the fabric pickup is never express. Then the customer's free trips (this
    /// month's first, then admin grants) make trips free, fabric run first. The rider's pay is always taken from the
    /// tariff fee, so TailorFit covers whatever the customer doesn't pay.
    /// </summary>
    private async Task<Result<DeliveryQuote>> QuoteDeliveryAsync(
        DeliveryQuoteRequest wanted, string country, string currency, PricingRule riderFeeRule, string customerUserId,
        DateTimeOffset moment, CancellationToken ct)
    {
        if (wanted.DeliveryMeters < 0 || wanted.MaterialPickupMeters < 0) return Error.Validation("Distances can't be negative.");

        var tariff = DeliveryTariff.Resolve(await tariffs.ListForCountryAsync(country, ct), country, wanted.City, currency, moment);
        if (tariff is null) return Error.Validation(NoTariff(wanted.City));

        var fixedFee = riderFeeRule.Scope == PricingScope.Customer ? riderFeeRule : null;
        DeliveryTripQuote Trip(string kind, long meters, bool express)
        {
            var tariffFee = DeliveryPricing.CustomerFee(tariff, meters, express);
            var fee = fixedFee is null ? tariffFee : new DeliveryTripFee(meters, fixedFee.RiderFeePerLegMinor!.Value, 0, 0, tariffFee.ExpressMinor, 0);
            return new DeliveryTripQuote(
                kind, meters, fee.BaseMinor, fee.DistanceFeeMinor, fee.HandlingMinor, fee.ExpressMinor, fee.LongDistanceMinor, fee.TotalMinor,
                RiderBasisMinor: tariffFee.TotalMinor);
        }

        var trips = new List<DeliveryTripQuote>();
        if (wanted.MaterialPickupMeters is { } pickupMeters) trips.Add(Trip("MaterialPickup", pickupMeters, express: false));
        trips.Add(Trip("Delivery", wanted.DeliveryMeters, wanted.Express));
        trips = await ApplyFreeTripsAsync(customerUserId, trips, moment, ct);
        var bufferOn = ((await settings.FindAsync(ct)) ?? DeliverySettings.Default()).ExtrasBufferEnabled;
        return new DeliveryQuote(tariff.Id, fixedFee?.Id, trips, trips.Sum(t => t.TotalMinor), bufferOn ? tariff.ExtrasBufferMinor : 0);
    }

    private async Task<List<DeliveryTripQuote>> ApplyFreeTripsAsync(
        string customerUserId, List<DeliveryTripQuote> trips, DateTimeOffset moment, CancellationToken ct)
    {
        var payable = trips.Where(t => t.TotalMinor > 0).ToList();
        if (payable.Count == 0) return trips;

        var sources = new Queue<FreeTripSource>((await freeTrips.AvailableAsync(customerUserId, moment, ct)).Next(payable.Count));
        return trips
            .Select(t => t.TotalMinor > 0 && sources.TryDequeue(out var source)
                ? t with { BaseMinor = 0, DistanceFeeMinor = 0, HandlingMinor = 0, ExpressMinor = 0, LongDistanceMinor = 0, TotalMinor = 0, FreeTrip = source.ToString() }
                : t)
            .ToList();
    }

    private static string NoTariff(string city) =>
        $"TailorFit doesn't deliver to {city.Trim()} yet. Choose to collect from the tailor instead.";

    private async Task<(PricingSnapshot Snapshot, ResolvedPricing Resolved)> ResolveRulesAsync(
        string customerUserId, string tailorUserId, string? riderUserId, DateTimeOffset moment, CancellationToken ct)
    {
        var parties = new PricingParties(customerUserId, tailorUserId, riderUserId);
        var resolved = PricingResolver.Resolve(await rules.ListRelevantAsync(parties, ct), parties, moment);

        var commission = resolved.Commission.CommissionBps!.Value;
        var riderCommission = resolved.RiderCommission.RiderCommissionBps!.Value;
        var snapshot = new PricingSnapshot(
            commission,
            PricingRule.MaxBasisPoints - commission,
            resolved.RiderFee.RiderFeePerLegMinor!.Value,
            riderCommission,
            PricingRule.MaxBasisPoints - riderCommission,
            resolved.RiderFee.Currency,
            resolved.Commission.Id,
            resolved.RiderFee.Id,
            resolved.RiderCommission.Id,
            moment,
            resolved.ServiceFee?.CustomerServiceFeeBps ?? 0,
            resolved.ServiceFee?.Id);
        return (snapshot, resolved);
    }
}

/// <summary>Creates the first global rule (tailor 80/20, configured delivery fee, rider 90/10) if none exists.</summary>
public sealed class PricingSeeder(IPricingRuleRepository rules, PricingDefaults defaults, TimeProvider clock)
{
    public const string SystemUserId = "system";

    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await rules.AnyGlobalAsync(ct)) return;

        var draft = new PricingRuleDraft(
            PricingScope.Global, null, defaults.CommissionBps, defaults.RiderFeePerLegMinor, defaults.RiderCommissionBps,
            DateTimeOffset.UnixEpoch, "Launch default (decision 2)");
        rules.Add(PricingRule.Create(draft, SystemUserId, clock.GetUtcNow()));
        await rules.SaveChangesAsync(ct);
    }
}
