using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Riders.Contracts;
using TailorFit.Modules.Riders.Domain;

namespace TailorFit.Modules.Riders.Application;

/// <summary>Reserves a document slot and returns a pre-signed PUT URL for the licence or vehicle photo.</summary>
public sealed class RequestRiderDocumentUpload(
    IRiderProfileRepository profiles, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<RiderDocumentUploadResponse>> HandleAsync(
        string userId, RiderDocumentUploadRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<RiderDocumentType>(request.Type, out var type))
            return Error.Validation($"type must be one of {WireEnum.Names<RiderDocumentType>()}.");

        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!RiderKycRules.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", RiderKycRules.AllowedContentTypes.Keys)}.");

        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanEditKyc) return Error.Conflict($"Documents can't change while verification is {profile.Status}.");
        if (!profile.HasRoomFor(type)) return Error.Conflict($"A {type} is already uploaded. Remove it first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var document = profile.AddDocument(type, contentType, clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        return new RiderDocumentUploadResponse(
            document.Id, type.ToString(), storage.CreatePresignedPutUrl(document.ObjectKey, contentType));
    }
}

/// <summary>Deletes the stored photo, then the record, so a failed storage delete leaves nothing orphaned.</summary>
public sealed class RemoveRiderDocument(
    IRiderProfileRepository profiles, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string documentId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanEditKyc) return Error.Conflict($"Documents can't change while verification is {profile.Status}.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var document = profile.RemoveDocument(documentId, clock.GetUtcNow());
        if (document is null) return Error.NotFound();

        await storage.DeleteObjectsAsync([document.ObjectKey], ct);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        return true;
    }
}
