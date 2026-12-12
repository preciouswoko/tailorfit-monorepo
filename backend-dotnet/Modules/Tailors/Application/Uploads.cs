using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>Reserves a photo slot and returns a pre-signed PUT URL for the upload.</summary>
public sealed class RequestTailorPhotoUpload(ITailorProfileRepository profiles, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<PhotoUploadResponse>> HandleAsync(string userId, PhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!TailorPhoto.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", TailorPhoto.AllowedContentTypes.Keys)}.");

        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanAddPhoto) return Error.Conflict($"A profile holds at most {TailorProfile.MaxPhotos} photos. Remove one first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = profile.AddPhoto(contentType, clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        return new PhotoUploadResponse(photo.Id, storage.CreatePresignedPutUrl(photo.ObjectKey, contentType));
    }
}

/// <summary>Deletes the stored photo, then the record, so a failed storage delete leaves nothing orphaned.</summary>
public sealed class RemoveTailorPhoto(ITailorProfileRepository profiles, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string photoId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = profile.RemovePhoto(photoId, clock.GetUtcNow());
        if (photo is null) return Error.NotFound();

        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        await storage.DeleteObjectsAsync([photo.ObjectKey], ct);
        return true;
    }
}

/// <summary>Adds a KYC document while the profile is Draft or Rejected and returns a pre-signed PUT URL.</summary>
public sealed class RequestKycDocumentUpload(ITailorProfileRepository profiles, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<KycUploadResponse>> HandleAsync(string userId, KycUploadRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<KycDocumentType>(request.Type, out var type))
            return Error.Validation($"type must be one of {WireEnum.Names<KycDocumentType>()}.");

        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!KycRules.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", KycRules.AllowedContentTypes.Keys)}.");

        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanEditKyc) return Error.Conflict($"KYC documents can't change while verification is {profile.Status}.");
        if (!profile.HasRoomFor(type)) return Error.Conflict($"At most {KycRules.MaxDocumentsOf(type)} {type} documents. Remove one first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var document = profile.AddKycDocument(type, contentType, clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        return new KycUploadResponse(document.Id, type.ToString(), storage.CreatePresignedPutUrl(document.ObjectKey, contentType));
    }
}

public sealed class RemoveKycDocument(ITailorProfileRepository profiles, IObjectStorage storage, TimeProvider clock)
{
    public async Task<Result<bool>> HandleAsync(string userId, string documentId, CancellationToken ct = default)
    {
        var profile = await profiles.FindByUserAsync(userId, ct);
        if (profile is null) return Error.NotFound(Messages.NoProfile);
        if (!profile.CanEditKyc) return Error.Conflict($"KYC documents can't change while verification is {profile.Status}.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var document = profile.RemoveKycDocument(documentId, clock.GetUtcNow());
        if (document is null) return Error.NotFound();

        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        await storage.DeleteObjectsAsync([document.ObjectKey], ct);
        return true;
    }
}
