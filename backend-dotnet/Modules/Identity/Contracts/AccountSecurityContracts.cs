using TailorFit.BuildingBlocks.Application;

namespace TailorFit.Modules.Identity.Contracts;

/// <summary>A sign-in that needs the 6-digit code emailed to <see cref="SentTo"/>.</summary>
public record LoginChallengeResponse(string ChallengeId, string SentTo, DateTimeOffset ExpiresAtUtc);

public record VerifyLoginRequest(string? ChallengeId, string? Code);

/// <summary>Either a session, or a challenge to finish at /api/auth/login/verify.</summary>
public record LoginOutcome(AuthResponse? Session, LoginChallengeResponse? Challenge);

public record KnownDeviceResponse(
    string Id,
    string Label,
    DateTimeOffset FirstSeenAtUtc,
    DateTimeOffset LastSeenAtUtc,
    string? LastIpAddress,
    string? LastCountry,
    bool IsCurrent = false);

public record SecurityEventResponse(
    string Id,
    string UserId,
    string Type,
    DateTimeOffset CreatedAtUtc,
    string? IpAddress,
    string? Country,
    double? Latitude,
    double? Longitude,
    string? DeviceLabel,
    string? Detail);

public record UserSecurityOverviewResponse(
    string UserId,
    DateTimeOffset? LastActiveAtUtc,
    bool IsDormant,
    IReadOnlyList<KnownDeviceResponse> Devices,
    IReadOnlyList<SecurityEventResponse> RecentEvents);

/// <summary>Lets other modules geo-tag sensitive actions (KYC submission, payout bank account changes).</summary>
public interface ISecurityEvents
{
    Task RecordAsync(string userId, string type, ClientOrigin origin, string? detail = null, CancellationToken ct = default);
}

/// <summary>Account state other modules must respect, for example payouts stay frozen while an account is dormant.</summary>
public interface IAccountStatus
{
    Task<bool> IsDormantAsync(string userId, CancellationToken ct = default);
}

/// <summary>Security event types other modules record through <see cref="ISecurityEvents"/>.</summary>
public static class SecurityEventNames
{
    public const string KycSubmitted = "KycSubmitted";

    /// <summary>A tailor or rider added or changed the bank account their payouts go to.</summary>
    public const string PayoutAccountChanged = "PayoutAccountChanged";
}
