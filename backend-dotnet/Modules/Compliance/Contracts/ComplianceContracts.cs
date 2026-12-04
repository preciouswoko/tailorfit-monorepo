namespace TailorFit.Modules.Compliance.Contracts;

public record NextOfKinRequest(string? FullName, string? Relationship, string? PhoneNumber, string? Address);

public record NextOfKinResponse(string FullName, string Relationship, string PhoneNumber, string Address);

public record GuarantorRequest(
    string? FullName,
    string? PhoneNumber,
    string? Email,
    string? Address,
    string? Occupation,
    string? Relationship,
    string? IdType,
    string? IdNumber);

public record GuarantorResponse(
    string Id,
    string FullName,
    string PhoneNumber,
    string? Email,
    string Address,
    string Occupation,
    string Relationship,
    string IdType,
    string IdNumber,
    string Status,
    string? RejectionReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DecidedAtUtc);

public record GuarantorInvestigationResponse(
    bool ContactChecked, bool IdChecked, bool AddressChecked, string? Notes, string? DecidedBy);

public record AdminGuarantorResponse(
    string Id,
    string FullName,
    string PhoneNumber,
    string? Email,
    string Address,
    string Occupation,
    string Relationship,
    string IdType,
    string IdNumber,
    string Status,
    string? RejectionReason,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DecidedAtUtc,
    string UserId,
    string UserEmail,
    string UserRole,
    GuarantorInvestigationResponse Investigation);

public record VerifyGuarantorRequest(bool ContactChecked, bool IdChecked, bool AddressChecked, string? Notes);

public record RejectGuarantorRequest(string? Reason, string? Notes);

public record DueDiligenceStatusResponse(
    string UserId,
    string Role,
    string Level,
    IReadOnlyList<string> Missing,
    NextOfKinResponse? NextOfKin,
    IReadOnlyList<GuarantorResponse> Guarantors,
    int GuarantorsRequired,
    bool CanRiderGoOnline);

public record CreateBlacklistEntryRequest(string? Kind, string? Value, string? Reason, string? Evidence);

public record RemoveBlacklistEntryRequest(string? Reason);

public record BlacklistEntryResponse(
    string Id,
    string Kind,
    string Value,
    string Reason,
    string? Evidence,
    string CreatedBy,
    DateTimeOffset CreatedAtUtc,
    string? RemovedBy,
    DateTimeOffset? RemovedAtUtc,
    string? RemovalReason);

/// <summary>Values to check against the blacklist. Each is normalized the way entries are; null values are skipped.</summary>
public record BlacklistCheck(
    string? Email = null,
    string? PhoneNumber = null,
    string? DeviceId = null,
    string? IdNumber = null,
    string? BankAccount = null);

/// <summary>Lets other modules refuse blacklisted people: Identity at sign-up, sign-in and session renewal; payouts later.</summary>
public interface IBlacklist
{
    Task<bool> IsBlacklistedAsync(BlacklistCheck check, CancellationToken ct = default);
}

/// <summary>Due diligence state other modules act on: rider dispatch (T19) and later order and payout limits.</summary>
public interface IDueDiligence
{
    /// <summary>None, Basic or Verified.</summary>
    Task<string> GetLevelAsync(string userId, CancellationToken ct = default);

    /// <summary>True when the rider has at least one Verified guarantor.</summary>
    Task<bool> CanRiderGoOnlineAsync(string userId, CancellationToken ct = default);
}
