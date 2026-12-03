namespace TailorFit.BuildingBlocks.Application;

/// <summary>Private object storage for photos and generated assets, accessed by short-lived pre-signed URLs.</summary>
public interface IObjectStorage
{
    bool IsConfigured { get; }
    string CreatePresignedPutUrl(string objectKey, string contentType, int expiresMinutes = 15);
    string CreatePresignedGetUrl(string objectKey, int expiresMinutes = 15);

    /// <summary>True when the object has been uploaded (and not deleted). Used to confirm a pre-signed upload finished.</summary>
    Task<bool> ExistsAsync(string objectKey, CancellationToken ct);

    /// <summary>Deletes the given objects and returns how many keys were sent for deletion.</summary>
    Task<int> DeleteObjectsAsync(IReadOnlyCollection<string> objectKeys, CancellationToken ct);
}
