import '../entities/tailor_studio_entities.dart';

abstract interface class TailorStudioRepository {
  /// Returns `null` when the tailor has not created a profile yet (HTTP 404).
  Future<TailorProfile?> getMyProfile();

  Future<TailorProfile> saveMyProfile(SaveTailorProfileInput input);

  Future<void> uploadShowcasePhoto(PickedUploadFile file);

  Future<void> deleteShowcasePhoto(String photoId);

  Future<void> uploadKycDocument({
    required KycDocumentType type,
    required PickedUploadFile file,
  });

  Future<void> deleteKycDocument(String documentId);

  Future<TailorProfile> submitKyc();

  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  });

  Future<TailorDesign> getMyDesign(String designId);

  Future<TailorDesign> createDesign(SaveDesignInput input);

  Future<TailorDesign> updateDesign(String designId, SaveDesignInput input);

  Future<void> archiveDesign(String designId);

  Future<void> uploadDesignPhoto({
    required String designId,
    required PickedUploadFile file,
  });

  Future<void> deleteDesignPhoto({
    required String designId,
    required String photoId,
  });

  Future<void> uploadDesignVideo({
    required String designId,
    required PickedUploadFile file,
  });

  Future<void> deleteDesignVideo(String designId);

  Future<TailorDesign> publishDesign(String designId);

  Future<TailorDesign> unpublishDesign(String designId);
}
