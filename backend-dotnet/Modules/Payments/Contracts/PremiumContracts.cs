namespace TailorFit.Modules.Payments.Contracts;

public sealed record PremiumSubscriptionResponse(
    bool IsPremium,
    string Status,
    DateTimeOffset? PremiumUntilUtc,
    DateTimeOffset? RenewsAtUtc,
    bool Available,
    long PriceMinor,
    string Currency,
    int FreeScansPerMonth,
    bool CanCancel,
    bool HasPendingCheckout);

public sealed record PremiumCheckoutResponse(string Reference, string AuthorizationUrl, string? AccessCode, long AmountMinor, string Currency);

public sealed record PremiumManageLinkResponse(string Url);

public sealed record PremiumSettingsResponse(
    bool Enabled, long PriceMinor, string Currency, int FreeScansPerMonth, string? ProviderPlanCode, DateTimeOffset UpdatedAtUtc,
    string? UpdatedByUserId);

public sealed record SavePremiumSettingsRequest(bool? Enabled, long? PriceMinor, string? Currency, int? FreeScansPerMonth);

public sealed record SubscriptionChargeResponse(
    string Reference, long AmountMinor, string Currency, DateTimeOffset PaidAtUtc, DateTimeOffset PaidThroughUtc);

public sealed record AdminPremiumSubscriptionResponse(
    string UserId,
    PremiumSubscriptionResponse Subscription,
    string? ProviderSubscriptionCode,
    string? ProviderCustomerCode,
    string? ProviderStatus,
    DateTimeOffset? LastSyncedAtUtc,
    IReadOnlyList<SubscriptionChargeResponse> Charges);

/// <summary>What one user's Premium gives them right now. Other modules (Measurement) read it through <see cref="IPremiumAccess"/>.</summary>
public sealed record PremiumAccess(bool IsPremium, DateTimeOffset? PremiumUntilUtc, int FreeScansPerMonth);

public interface IPremiumAccess
{
    Task<PremiumAccess> GetAsync(string userId, CancellationToken ct = default);
}
