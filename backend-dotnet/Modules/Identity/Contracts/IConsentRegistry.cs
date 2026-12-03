namespace TailorFit.Modules.Identity.Contracts;

/// <summary>Lets other modules check a user's recorded consent before processing their data (NDPA).</summary>
public interface IConsentRegistry
{
    /// <summary>True when the user has an active consent for the purpose under its current policy version.</summary>
    Task<bool> HasCurrentConsentAsync(string userId, string purpose, CancellationToken ct = default);
}

/// <summary>Consent purposes other modules refer to.</summary>
public static class ConsentPurposes
{
    public const string BodyScanProcessing = "BodyScanProcessing";
}
