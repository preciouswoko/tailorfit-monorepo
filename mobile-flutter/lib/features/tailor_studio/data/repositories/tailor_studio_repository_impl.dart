import '../../domain/entities/tailor_studio_entities.dart';
import '../../domain/repositories/tailor_studio_repository.dart';
import '../datasources/tailor_studio_remote_datasource.dart';

class TailorStudioRepositoryImpl implements TailorStudioRepository {
  final TailorStudioRemoteDatasource _remote;

  TailorStudioRepositoryImpl(this._remote);

  @override
  Future<TailorProfile?> getMyProfile() => _remote.getMyProfile();

  @override
  Future<TailorProfile> saveMyProfile(SaveTailorProfileInput input) =>
      _remote.saveMyProfile(input);

  @override
  Future<void> uploadShowcasePhoto(PickedUploadFile file) async {
    final ticket = await _remote.requestShowcasePhotoUpload(file.contentType);
    try {
      await _remote.uploadPresignedBytes(
        uploadUrl: ticket.uploadUrl,
        bytes: file.bytes,
        contentType: file.contentType,
      );
    } catch (_) {
      try {
        await _remote.deleteShowcasePhoto(ticket.photoId);
      } catch (_) {}
      rethrow;
    }
  }

  @override
  Future<void> deleteShowcasePhoto(String photoId) =>
      _remote.deleteShowcasePhoto(photoId);

  @override
  Future<void> uploadKycDocument({
    required KycDocumentType type,
    required PickedUploadFile file,
  }) async {
    final ticket = await _remote.requestKycDocumentUpload(
      type: type,
      contentType: file.contentType,
    );
    try {
      await _remote.uploadPresignedBytes(
        uploadUrl: ticket.uploadUrl,
        bytes: file.bytes,
        contentType: file.contentType,
      );
    } catch (_) {
      try {
        await _remote.deleteKycDocument(ticket.documentId);
      } catch (_) {}
      rethrow;
    }
  }

  @override
  Future<void> deleteKycDocument(String documentId) =>
      _remote.deleteKycDocument(documentId);

  @override
  Future<TailorProfile> submitKyc() => _remote.submitKyc();

  @override
  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  }) =>
      _remote.getMyDesigns(status: status, page: page, pageSize: pageSize);

  @override
  Future<TailorDesign> getMyDesign(String designId) =>
      _remote.getMyDesign(designId);

  @override
  Future<TailorDesign> createDesign(SaveDesignInput input) =>
      _remote.createDesign(input);

  @override
  Future<TailorDesign> updateDesign(String designId, SaveDesignInput input) =>
      _remote.updateDesign(designId, input);

  @override
  Future<void> archiveDesign(String designId) =>
      _remote.archiveDesign(designId);

  @override
  Future<void> uploadDesignPhoto({
    required String designId,
    required PickedUploadFile file,
  }) async {
    final ticket = await _remote.requestDesignPhotoUpload(
      designId: designId,
      contentType: file.contentType,
    );
    try {
      await _remote.uploadPresignedBytes(
        uploadUrl: ticket.uploadUrl,
        bytes: file.bytes,
        contentType: file.contentType,
      );
    } catch (_) {
      try {
        await _remote.deleteDesignPhoto(
          designId: designId,
          photoId: ticket.photoId,
        );
      } catch (_) {}
      rethrow;
    }
  }

  @override
  Future<void> deleteDesignPhoto({
    required String designId,
    required String photoId,
  }) =>
      _remote.deleteDesignPhoto(designId: designId, photoId: photoId);

  @override
  Future<void> uploadDesignVideo({
    required String designId,
    required PickedUploadFile file,
  }) async {
    final ticket = await _remote.requestDesignVideoUpload(
      designId: designId,
      contentType: file.contentType,
    );
    try {
      await _remote.uploadPresignedBytes(
        uploadUrl: ticket.uploadUrl,
        bytes: file.bytes,
        contentType: file.contentType,
      );
    } catch (_) {
      try {
        await _remote.deleteDesignVideo(designId);
      } catch (_) {}
      rethrow;
    }
  }

  @override
  Future<void> deleteDesignVideo(String designId) =>
      _remote.deleteDesignVideo(designId);

  @override
  Future<TailorDesign> publishDesign(String designId) =>
      _remote.publishDesign(designId);

  @override
  Future<TailorDesign> unpublishDesign(String designId) =>
      _remote.unpublishDesign(designId);
}
