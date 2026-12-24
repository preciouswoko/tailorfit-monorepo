using TailorFit.BuildingBlocks.Application;
using TailorFit.Modules.Audit.Contracts;
using TailorFit.Modules.Tailors.Contracts;
using TailorFit.Modules.Tailors.Domain;

namespace TailorFit.Modules.Tailors.Application;

/// <summary>
/// Admin-assisted uploads on behalf of any tailor: studio portfolio photos, KYC documents, and catalogue designs (T35).
/// Every write is recorded in the audit log under <see cref="AuditActions.TailorAdminUpload"/>.
/// </summary>
public sealed class AdminTailorUploads(
    ITailorProfileRepository profiles,
    IDesignRepository designs,
    IObjectStorage storage,
    DesignMapper designMapper,
    IAuditLog audit,
    TimeProvider clock)
{
    public async Task<Result<PhotoUploadResponse>> RequestPhotoUploadAsync(
        string adminUserId, string tailorId, PhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!TailorPhoto.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", TailorPhoto.AllowedContentTypes.Keys)}.");

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (!profile.CanAddPhoto)
            return Error.Conflict($"A profile holds at most {TailorProfile.MaxPhotos} photos. Remove one first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = profile.AddPhoto(contentType, clock.GetUtcNow());
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Uploaded studio photo {photo.Id} ({contentType}) on behalf of tailor",
            ct);

        return new PhotoUploadResponse(photo.Id, storage.CreatePresignedPutUrl(photo.ObjectKey, contentType));
    }

    public async Task<Result<bool>> RemovePhotoAsync(
        string adminUserId, string tailorId, string photoId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = profile.RemovePhoto(photoId, clock.GetUtcNow());
        if (photo is null) return Error.NotFound();

        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        await storage.DeleteObjectsAsync([photo.ObjectKey], ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Deleted studio photo {photo.Id} on behalf of tailor",
            ct);

        return true;
    }

    public async Task<Result<KycUploadResponse>> RequestKycUploadAsync(
        string adminUserId, string tailorId, KycUploadRequest request, CancellationToken ct = default)
    {
        if (!WireEnum.TryParse<KycDocumentType>(request.Type, out var type))
            return Error.Validation($"type must be one of {WireEnum.Names<KycDocumentType>()}.");

        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!KycRules.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", KycRules.AllowedContentTypes.Keys)}.");

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (!profile.HasRoomFor(type))
            return Error.Conflict($"At most {KycRules.MaxDocumentsOf(type)} {type} documents. Remove one first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var document = profile.AddKycDocument(type, contentType, clock.GetUtcNow(), allowAnyStatus: true);
        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Uploaded KYC document {document.Id} ({type}, {contentType}) on behalf of tailor",
            ct);

        return new KycUploadResponse(document.Id, type.ToString(), storage.CreatePresignedPutUrl(document.ObjectKey, contentType));
    }

    public async Task<Result<bool>> RemoveKycAsync(
        string adminUserId, string tailorId, string documentId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var document = profile.RemoveKycDocument(documentId, clock.GetUtcNow(), allowAnyStatus: true);
        if (document is null) return Error.NotFound();

        if (!await profiles.TrySaveChangesAsync(ct)) return Error.Conflict(Messages.ChangedConcurrently);
        await storage.DeleteObjectsAsync([document.ObjectKey], ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Deleted KYC document {document.Id} ({document.Type}) on behalf of tailor",
            ct);

        return true;
    }

    public async Task<Result<PagedResponse<DesignResponse>>> ListDesignsAsync(
        string tailorId, string? status, PageRequest page, CancellationToken ct = default)
    {
        DesignStatus? filter = null;
        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!WireEnum.TryParse<DesignStatus>(status, out var parsed) || parsed == DesignStatus.Archived)
                return Error.Validation("status must be Draft or Published.");
            filter = parsed;
        }

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();

        var (items, total) = await designs.ListOwnAsync(profile.Id, filter, page, ct);
        return new PagedResponse<DesignResponse>(
            items.Select(designMapper.ToResponse).ToList(),
            page.Page,
            page.PageSize,
            total);
    }

    public async Task<Result<DesignResponse>> CreateDesignAsync(
        string adminUserId, string tailorId, SaveDesignRequest request, CancellationToken ct = default)
    {
        var (details, invalid) = Design.Validate(
            request.Title, request.Description, request.Category, request.PriceMinor, request.TurnaroundDays, request.IsAvailable);
        if (details is null) return Error.Validation(invalid);

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();
        if (await designs.CountActiveAsync(profile.Id, ct) >= Design.MaxPerTailor)
            return Error.Conflict($"A catalogue holds at most {Design.MaxPerTailor} designs. Archive one first.");

        var design = Design.Create(profile.Id, details, clock.GetUtcNow());
        designs.Add(design);
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Created draft design {design.Id} \"{design.Title}\" on behalf of tailor",
            ct);

        return designMapper.ToResponse(design);
    }

    public async Task<Result<PhotoUploadResponse>> RequestDesignPhotoUploadAsync(
        string adminUserId, string tailorId, string designId, PhotoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!TailorPhoto.AllowedContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", TailorPhoto.AllowedContentTypes.Keys)}.");

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();

        var design = await designs.FindOwnAsync(profile.Id, designId, ct);
        if (design is null) return Error.NotFound();
        if (!design.CanAddPhoto)
            return Error.Conflict($"A design holds at most {Design.MaxPhotos} photos. Remove one first.");
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var photo = design.AddPhoto(contentType, clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Uploaded design photo {photo.Id} for design {design.Id} on behalf of tailor",
            ct);

        return new PhotoUploadResponse(photo.Id, storage.CreatePresignedPutUrl(photo.ObjectKey, contentType));
    }

    public async Task<Result<VideoUploadResponse>> RequestDesignVideoUploadAsync(
        string adminUserId, string tailorId, string designId, VideoUploadRequest request, CancellationToken ct = default)
    {
        var contentType = request.ContentType?.Trim().ToLowerInvariant() ?? string.Empty;
        if (!Design.AllowedVideoContentTypes.ContainsKey(contentType))
            return Error.Validation($"contentType must be one of {string.Join(", ", Design.AllowedVideoContentTypes.Keys)}.");

        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();

        var design = await designs.FindOwnAsync(profile.Id, designId, ct);
        if (design is null) return Error.NotFound();
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var previousKey = design.SetVideo(contentType, clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        if (previousKey is not null) await storage.DeleteObjectsAsync([previousKey], ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Uploaded showcase video ({contentType}) for design {design.Id} on behalf of tailor",
            ct);

        return new VideoUploadResponse(design.VideoObjectKey!, storage.CreatePresignedPutUrl(design.VideoObjectKey!, contentType));
    }

    public async Task<Result<bool>> RemoveDesignVideoAsync(
        string adminUserId, string tailorId, string designId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();

        var design = await designs.FindOwnAsync(profile.Id, designId, ct);
        if (design is null) return Error.NotFound();
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var previousKey = design.RemoveVideo(clock.GetUtcNow());
        if (previousKey is null) return Error.NotFound();

        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);
        await storage.DeleteObjectsAsync([previousKey], ct);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Deleted showcase video for design {design.Id} on behalf of tailor",
            ct);

        return true;
    }

    public async Task<Result<DesignResponse>> PublishDesignAsync(
        string adminUserId, string tailorId, string designId, CancellationToken ct = default)
    {
        var profile = await profiles.FindAsync(tailorId, ct);
        if (profile is null) return Error.NotFound();

        var design = await designs.FindOwnAsync(profile.Id, designId, ct);
        if (design is null) return Error.NotFound();
        if (!storage.IsConfigured) return Error.Unavailable(Messages.StorageUnavailable);

        var finished = false;
        foreach (var photo in design.Photos)
        {
            if (await storage.ExistsAsync(photo.ObjectKey, ct)) { finished = true; break; }
        }
        if (!finished) return Error.Validation("Upload at least one photo of the design before publishing it.");

        design.Publish(clock.GetUtcNow());
        if (!await designs.TrySaveChangesAsync(ct)) return Error.Conflict(DesignMessages.ChangedConcurrently);

        await audit.RecordAsync(
            adminUserId,
            AuditActions.TailorAdminUpload,
            AuditSubjectTypes.Tailor,
            profile.Id,
            $"Published design {design.Id} \"{design.Title}\" on behalf of tailor",
            ct);

        return designMapper.ToResponse(design);
    }
}
