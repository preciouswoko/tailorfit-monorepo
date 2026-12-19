using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Compliance.Domain;

namespace TailorFit.Modules.Compliance.Application;

public interface INextOfKinRepository
{
    Task<NextOfKin?> FindAsync(string userId, CancellationToken ct = default);
    void Add(NextOfKin nextOfKin);

    /// <summary>Saves, or returns false when a racing request saved first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface IGuarantorRepository
{
    /// <summary>The user's guarantors that are not removed, by slot.</summary>
    Task<IReadOnlyList<Guarantor>> ListForUserAsync(string userId, CancellationToken ct = default);

    Task<Guarantor?> FindAsync(string guarantorId, CancellationToken ct = default);

    /// <summary>Guarantors not removed with the status, oldest submission first.</summary>
    Task<PagedResponse<Guarantor>> ListByStatusAsync(GuarantorStatus status, PageRequest page, CancellationToken ct = default);

    void Add(Guarantor guarantor);

    /// <summary>Saves, or returns false when a racing request changed the guarantor or took the slot first.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface IBlacklistRepository
{
    Task<bool> AnyActiveAsync(IReadOnlyCollection<(BlacklistKind Kind, string Value)> values, CancellationToken ct = default);
    Task<BlacklistEntry?> FindAsync(string entryId, CancellationToken ct = default);

    Task<PagedResponse<BlacklistEntry>> ListAsync(
        BlacklistKind? kind, string? search, bool includeRemoved, PageRequest page, CancellationToken ct = default);

    void Add(BlacklistEntry entry);

    /// <summary>Saves, or returns false when the value is already blacklisted or the entry changed meanwhile.</summary>
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface ICustomerKycRepository
{
    Task<CustomerKyc?> FindByUserAsync(string userId, CancellationToken ct = default);
    Task<CustomerKyc?> FindAsync(string kycId, CancellationToken ct = default);
    Task<PagedResponse<CustomerKyc>> ListByStatusAsync(CustomerKycStatus status, PageRequest page, CancellationToken ct = default);
    void Add(CustomerKyc kyc);
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

public interface IKycConfirmationAttachmentRepository
{
    Task<IReadOnlyList<KycConfirmationAttachment>> ListAsync(
        KycConfirmationSubjectType subjectType, string subjectId, CancellationToken ct = default);
    Task<KycConfirmationAttachment?> FindAsync(string attachmentId, CancellationToken ct = default);
    void Add(KycConfirmationAttachment attachment);
    void Remove(KycConfirmationAttachment attachment);
    Task<bool> TrySaveChangesAsync(CancellationToken ct = default);
}

internal static class Messages
{
    public const string ChangedConcurrently = "This was changed by another request. Reload and try again.";
    public const string GuarantorBlacklisted = "This guarantor can't be accepted. Contact support.";
    public const string StorageUnavailable = "Document storage is not configured.";
    public const string NoCustomerKyc = "Save your ID details first (PUT /api/compliance/me/kyc).";
}

internal static class WireEnum
{
    public static bool TryParse<T>(string? value, out T result) where T : struct, Enum
    {
        result = default;
        var name = Enum.GetNames<T>().FirstOrDefault(n => string.Equals(n, value?.Trim(), StringComparison.OrdinalIgnoreCase));
        return name is not null && Enum.TryParse(name, out result);
    }

    public static string Names<T>() where T : struct, Enum => string.Join(", ", Enum.GetNames<T>());
}
