import '../entities/measurement_entities.dart';
import '../services/scan_photo_capture_service.dart';
import '../../../../shared/entities/gender.dart';

abstract interface class MeasurementRepository {
  Future<List<MeasurementSetSummary>> getSets();

  Future<MeasurementSet> getSet(String setId);

  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  });

  Future<MeasurementSet> updateSet({
    required String setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  });

  Future<MeasurementVersion> addVersion({
    required String setId,
    required MeasurementValues values,
    String? notes,
  });

  Future<MeasurementVersion> getVersion({
    required String setId,
    required int number,
  });

  /// When the measurements are due for a retake, and whether reminders are on.
  Future<MeasurementReminder> getReminder();

  Future<MeasurementReminder> setReminderEnabled(bool enabled);
}

abstract interface class ScanRepository {
  Future<List<UserConsent>> getActiveConsents();

  Future<bool> hasCurrentBodyScanConsent();

  Future<UserConsent> grantBodyScanConsent();

  Future<void> withdrawBodyScanConsent();

  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  });

  /// Uploads front and side photos to pre-signed URLs and ALWAYS deletes any
  /// local temporary photo files from the device before returning (NDPA).
  Future<void> uploadScanPhotosAndCleanUp({
    required String frontUploadUrl,
    required String sideUploadUrl,
    required CapturedScanPhoto frontPhoto,
    required CapturedScanPhoto sidePhoto,
  });

  Future<void> dispatchScan(String scanId);

  Future<ScanResult> getScan(String scanId);

  Future<List<ScanResult>> getMyScans();

  Future<ScanDataDeleted> deleteMyScanData();
}
