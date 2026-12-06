using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Pricing.Contracts;
using TailorFit.Modules.Pricing.Domain;

namespace TailorFit.Modules.Pricing.Application;

public interface IDeliveryTariffRepository
{
    Task<(IReadOnlyList<DeliveryTariff> Items, int Total)> ListAsync(string? countryCode, PageRequest page, CancellationToken ct = default);

    /// <summary>The global tariffs plus every tariff for the country (read-only).</summary>
    Task<IReadOnlyList<DeliveryTariff>> ListForCountryAsync(string countryCode, CancellationToken ct = default);

    Task<DeliveryTariff?> FindAsync(string tariffId, CancellationToken ct = default);
    Task<bool> AnyGlobalAsync(CancellationToken ct = default);
    void Add(DeliveryTariff tariff);
    Task SaveChangesAsync(CancellationToken ct = default);
}

public interface IDeliverySettingsRepository
{
    /// <summary>The saved settings (tracked), or null when no admin has changed them yet.</summary>
    Task<DeliverySettings?> FindAsync(CancellationToken ct = default);

    void Add(DeliverySettings settings);

    /// <summary>False when another admin saved first; nothing is written.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

/// <summary>The global tariff seeded on first start, before an admin sets real rates.</summary>
public sealed record DeliveryTariffDefaults(
    string Currency, long BaseFeeMinor, long PerKmMinor, long HandlingFeeMinor, long ExpressFeeMinor, long ExtrasBufferMinor);

internal static class DeliveryTariffMapper
{
    public static DeliveryTariffResponse ToResponse(this DeliveryTariff t) => new(
        t.Id, t.Scope, t.CountryCode, t.City, t.Currency, t.BaseFeeMinor, t.PerKmMinor, t.HandlingFeeMinor, t.ExpressFeeMinor,
        t.LongDistanceFromKm, t.LongDistanceFeeMinor, t.ExtrasBufferMinor,
        t.EffectiveFromUtc, t.Reason, t.CreatedByUserId, t.CreatedAtUtc, t.RetiredAtUtc, t.RetiredByUserId, t.RetiredReason);
}

public sealed class ListDeliveryTariffs(IDeliveryTariffRepository tariffs)
{
    public async Task<PagedResponse<DeliveryTariffResponse>> HandleAsync(string? countryCode, PageRequest page, CancellationToken ct = default)
    {
        var country = string.IsNullOrWhiteSpace(countryCode) ? null : countryCode.Trim().ToUpperInvariant();
        var (items, total) = await tariffs.ListAsync(country, page, ct);
        return new PagedResponse<DeliveryTariffResponse>(items.Select(t => t.ToResponse()).ToList(), page.Page, page.PageSize, total);
    }
}

/// <summary>Adds delivery rates for the world, a country or a city. Placed orders and accepted jobs keep theirs.</summary>
public sealed class CreateDeliveryTariff(IDeliveryTariffRepository tariffs, IAuditLog audit, TimeProvider clock)
{
    private static readonly TimeSpan BackdateTolerance = TimeSpan.FromMinutes(1);

    public async Task<Result<DeliveryTariffResponse>> HandleAsync(string adminUserId, CreateDeliveryTariffRequest request, CancellationToken ct = default)
    {
        var now = clock.GetUtcNow();
        var effectiveFrom = request.EffectiveFromUtc ?? now;
        if (effectiveFrom < now - BackdateTolerance)
            return Error.Validation("effectiveFromUtc can't be in the past; placed orders keep the delivery fee they were priced with.");

        var draft = new DeliveryTariffDraft(
            request.CountryCode, request.City, request.Currency ?? string.Empty, request.BaseFeeMinor, request.PerKmMinor,
            request.HandlingFeeMinor, request.ExpressFeeMinor, request.LongDistanceFromKm, request.LongDistanceFeeMinor,
            request.ExtrasBufferMinor, effectiveFrom,
            request.Reason ?? string.Empty);
        var problem = draft.Validate();
        if (problem is not null) return Error.Validation(problem);

        var tariff = DeliveryTariff.Create(draft, adminUserId, now);
        tariffs.Add(tariff);
        await tariffs.SaveChangesAsync(ct);

        await audit.RecordAsync(
            adminUserId, AuditActions.DeliveryTariffCreated, AuditSubjectTypes.DeliveryTariff, tariff.Id,
            $"scope={tariff.Scope}; country={tariff.CountryCode}; city={tariff.City}; currency={tariff.Currency}; " +
            $"base={tariff.BaseFeeMinor}; perKm={tariff.PerKmMinor}; handling={tariff.HandlingFeeMinor}; express={tariff.ExpressFeeMinor}; " +
            $"longDistanceFromKm={tariff.LongDistanceFromKm}; longDistanceFee={tariff.LongDistanceFeeMinor}; " +
            $"extrasBuffer={tariff.ExtrasBufferMinor}; from={tariff.EffectiveFromUtc:O}; reason={tariff.Reason}",
            ct);
        return tariff.ToResponse();
    }
}

public sealed class RetireDeliveryTariff(IDeliveryTariffRepository tariffs, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<DeliveryTariffResponse>> HandleAsync(
        string adminUserId, string tariffId, RetireDeliveryTariffRequest request, CancellationToken ct = default)
    {
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");

        var tariff = await tariffs.FindAsync(tariffId, ct);
        if (tariff is null) return Error.NotFound();
        if (tariff.CountryCode is null) return Error.Conflict("The global tariff can't be retired; add a newer global tariff instead.");
        if (tariff.IsRetired) return Error.Conflict("Tariff is already retired.");

        tariff.Retire(adminUserId, request.Reason, clock.GetUtcNow());
        await tariffs.SaveChangesAsync(ct);
        await audit.RecordAsync(
            adminUserId, AuditActions.DeliveryTariffRetired, AuditSubjectTypes.DeliveryTariff, tariff.Id, $"reason: {request.Reason}", ct);
        return tariff.ToResponse();
    }
}

/// <summary>Seeds a global tariff once, when there is none, so checkout works before an admin sets real rates.</summary>
public sealed class DeliveryTariffSeeder(IDeliveryTariffRepository tariffs, DeliveryTariffDefaults defaults, TimeProvider clock)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        if (await tariffs.AnyGlobalAsync(ct)) return;
        tariffs.Add(DeliveryTariff.Create(
            new DeliveryTariffDraft(
                null, null, defaults.Currency, defaults.BaseFeeMinor, defaults.PerKmMinor, defaults.HandlingFeeMinor, defaults.ExpressFeeMinor,
                null, 0, defaults.ExtrasBufferMinor,
                DateTimeOffset.UnixEpoch, "Launch placeholder rates; set real rates per country and city in the portal"),
            PricingSeeder.SystemUserId, clock.GetUtcNow()));
        await tariffs.SaveChangesAsync(ct);
    }
}

internal static class DeliverySettingsMapper
{
    public static DeliverySettingsResponse ToResponse(this DeliverySettings s) =>
        new(s.ExtrasBufferEnabled, s.UpdatedAtUtc, s.UpdatedByUserId, s.Reason, s.FreeTripsPerMonth);
}

public sealed class GetDeliverySettings(IDeliverySettingsRepository settings)
{
    public async Task<DeliverySettingsResponse> HandleAsync(CancellationToken ct = default) =>
        ((await settings.FindAsync(ct)) ?? DeliverySettings.Default()).ToResponse();
}

/// <summary>
/// Turns the refundable extras buffer on or off and sets every customer's monthly free trips, for new checkouts
/// (audit-logged). Placed orders keep what they were charged.
/// </summary>
public sealed class UpdateDeliverySettings(IDeliverySettingsRepository settings, IAuditLog audit, TimeProvider clock)
{
    public async Task<Result<DeliverySettingsResponse>> HandleAsync(
        string adminUserId, UpdateDeliverySettingsRequest request, CancellationToken ct = default)
    {
        if (request.ExtrasBufferEnabled is null && request.FreeTripsPerMonth is null)
            return Error.Validation("Give extrasBufferEnabled, freeTripsPerMonth or both.");
        if (request.FreeTripsPerMonth is < 0 or > DeliverySettings.MaxFreeTripsPerMonth)
            return Error.Validation($"freeTripsPerMonth must be 0 to {DeliverySettings.MaxFreeTripsPerMonth}.");
        if (!PricingRuleDraft.IsValidReason(request.Reason))
            return Error.Validation($"reason is required and at most {PricingRule.MaxReasonLength} characters.");

        var current = await settings.FindAsync(ct);
        if (current is null)
        {
            current = DeliverySettings.Default();
            settings.Add(current);
        }

        current.Change(request.ExtrasBufferEnabled, request.FreeTripsPerMonth, adminUserId, request.Reason!, clock.GetUtcNow());
        if (!await settings.TrySaveChangesAsync(ct)) return Error.Conflict("Another admin changed the delivery settings. Reload and try again.");

        await audit.RecordAsync(
            adminUserId, AuditActions.DeliverySettingsChanged, AuditSubjectTypes.DeliveryTariff, DeliverySettings.SingletonId,
            $"extrasBufferEnabled={current.ExtrasBufferEnabled}; freeTripsPerMonth={current.FreeTripsPerMonth}; reason={current.Reason}", ct);
        return current.ToResponse();
    }
}
