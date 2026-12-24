import '../../domain/entities/measurement_entities.dart';
import '../../domain/repositories/measurement_repository.dart';
import '../../domain/services/scan_photo_capture_service.dart';
import '../datasources/measurement_remote_datasource.dart';
import '../../../../shared/entities/gender.dart';

class MeasurementRepositoryImpl
    implements MeasurementRepository, ScanRepository {
  final MeasurementRemoteDatasource _remote;

  MeasurementRepositoryImpl(this._remote);

  @override
  Future<List<MeasurementSetSummary>> getSets() => _remote.getSets();

  @override
  Future<MeasurementSet> getSet(String setId) => _remote.getSet(setId);

  @override
  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  }) {
    return _remote.createSet(
      name: name,
      relationship: relationship,
      gender: gender,
      values: values,
      notes: notes,
    );
  }

  @override
  Future<MeasurementSet> updateSet({
    required String setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  }) {
    return _remote.updateSet(
      setId: setId,
      name: name,
      relationship: relationship,
      gender: gender,
    );
  }

  @override
  Future<MeasurementVersion> addVersion({
    required String setId,
    required MeasurementValues values,
    String? notes,
  }) {
    return _remote.addVersion(setId: setId, values: values, notes: notes);
  }

  @override
  Future<MeasurementVersion> getVersion({
    required String setId,
    required int number,
  }) {
    return _remote.getVersion(setId: setId, number: number);
  }

  @override
  Future<MeasurementReminder> getReminder() => _remote.getReminder();

  @override
  Future<MeasurementReminder> setReminderEnabled(bool enabled) =>
      _remote.setReminderEnabled(enabled);

  @override
  Future<List<UserConsent>> getActiveConsents() => _remote.getActiveConsents();

  @override
  Future<bool> hasCurrentBodyScanConsent() async {
    final consents = await _remote.getActiveConsents();
    return consents.any((c) => c.isCurrentBodyScanConsent);
  }

  @override
  Future<UserConsent> grantBodyScanConsent() => _remote.grantBodyScanConsent();

  @override
  Future<void> withdrawBodyScanConsent() => _remote.withdrawBodyScanConsent();

  @override
  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  }) {
    return _remote.createScan(
      heightCm: heightCm,
      weightKg: weightKg,
      targetSetId: targetSetId,
      targetName: targetName,
      targetRelationship: targetRelationship,
      targetGender: targetGender,
    );
  }

  @override
  Future<void> uploadScanPhotosAndCleanUp({
    required String frontUploadUrl,
    required String sideUploadUrl,
    required CapturedScanPhoto frontPhoto,
    required CapturedScanPhoto sidePhoto,
  }) async {
    try {
      final frontBytes = await frontPhoto.readBytes();
      final sideBytes = await sidePhoto.readBytes();

      await _remote.uploadPresignedPhoto(
        uploadUrl: frontUploadUrl,
        bytes: frontBytes,
      );
      await _remote.uploadPresignedPhoto(
        uploadUrl: sideUploadUrl,
        bytes: sideBytes,
      );
    } finally {
      // NDPA policy: scan photos are never kept on the device after upload.
      await frontPhoto.deleteFromDevice();
      await sidePhoto.deleteFromDevice();
    }
  }

  @override
  Future<void> dispatchScan(String scanId) => _remote.dispatchScan(scanId);

  @override
  Future<ScanResult> getScan(String scanId) => _remote.getScan(scanId);

  @override
  Future<List<ScanResult>> getMyScans() => _remote.getMyScans();

  @override
  Future<ScanDataDeleted> deleteMyScanData() => _remote.deleteMyScanData();
}
