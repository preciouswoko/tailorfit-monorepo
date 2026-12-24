import 'dart:async';
import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/network/api_client.dart';
import '../../../../core/observability/client_error_reporter.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../data/datasources/measurement_remote_datasource.dart';
import '../../data/repositories/measurement_repository_impl.dart';
import '../../data/repositories/measurement_scan_history_repository.dart';
import '../../domain/entities/measurement_entities.dart';
import '../../domain/repositories/measurement_repository.dart';
import '../../domain/services/scan_photo_capture_service.dart';
import '../../../../shared/entities/gender.dart';

final _measurementRepoImplProvider = Provider<MeasurementRepositoryImpl>((ref) {
  final dio = ref.watch(apiClientProvider);
  return MeasurementRepositoryImpl(MeasurementRemoteDatasource(dio));
});

final measurementRepositoryProvider = Provider<MeasurementRepository>((ref) {
  return ref.watch(_measurementRepoImplProvider);
});

final scanRepositoryProvider = Provider<ScanRepository>((ref) {
  return ref.watch(_measurementRepoImplProvider);
});

final measurementScanHistoryRepositoryProvider =
    Provider<MeasurementScanHistoryRepository>((ref) {
  return MeasurementScanHistoryRepository(
    measurements: ref.watch(measurementRepositoryProvider),
    scans: ref.watch(scanRepositoryProvider),
  );
});

final scanPhotoCaptureServiceProvider =
    Provider<ScanPhotoCaptureService>((ref) {
  return CameraScanPhotoCaptureService();
});

/// Selected display unit across all Measure screens (`cm` or `in`).
/// API requests always convert to centimetres before sending.
final measurementUnitProvider = StateProvider<MeasurementUnit>((ref) {
  return MeasurementUnit.cm;
});

final measurementSetsProvider =
    FutureProvider.autoDispose<List<MeasurementSetSummary>>((ref) {
  return ref.watch(measurementRepositoryProvider).getSets();
});

final measurementSetDetailProvider =
    FutureProvider.autoDispose.family<MeasurementSet, String>((ref, setId) {
  return ref.watch(measurementRepositoryProvider).getSet(setId);
});

typedef VersionLookup = ({String setId, int number});

final measurementVersionProvider = FutureProvider.autoDispose
    .family<MeasurementVersion, VersionLookup>((ref, lookup) {
  return ref
      .watch(measurementRepositoryProvider)
      .getVersion(setId: lookup.setId, number: lookup.number);
});

final myScansProvider = FutureProvider.autoDispose<List<ScanResult>>((ref) {
  return ref.watch(scanRepositoryProvider).getMyScans();
});

/// Cached scan consistency results matched by `scanId` for one measurement set.
/// Watches [measurementSetDetailProvider] so refreshing history refreshes scores.
final setScanConsistencyProvider = FutureProvider.autoDispose
    .family<Map<int, ScanResult>, String>((ref, setId) async {
  final set = await ref.watch(measurementSetDetailProvider(setId).future);
  return ref
      .watch(measurementScanHistoryRepositoryProvider)
      .loadScanResultsForSet(set);
});

final measurementReminderProvider =
    FutureProvider.autoDispose<MeasurementReminder>((ref) {
  return ref.watch(measurementRepositoryProvider).getReminder();
});

final hasBodyScanConsentProvider = FutureProvider.autoDispose<bool>((ref) {
  return ref.watch(scanRepositoryProvider).hasCurrentBodyScanConsent();
});

/// Polling interval for `GET /api/scans/{scanId}` (overridable in tests).
final scanPollIntervalProvider = Provider<Duration>((ref) {
  return const Duration(seconds: 2);
});

final scanMaxPollAttemptsProvider = Provider<int>((ref) {
  return 30;
});

enum QuickScanStep {
  checkingConsent,
  needsConsent,
  detailsAndCapture,
  uploading,
  processing,
  completed,
  failed,
}

class QuickScanState {
  final QuickScanStep step;
  final bool consentVerified;
  final double? heightCm;
  final double? weightKg;
  final String? targetSetId;
  final String? targetName;
  final MeasurementRelationship? targetRelationship;
  final Gender? targetGender;
  final bool hasFrontPhoto;
  final bool hasSidePhoto;
  final Uint8List? frontPreviewBytes;
  final Uint8List? sidePreviewBytes;
  final bool submittingConsent;
  final String? statusMessage;
  final ScanResult? result;
  final AppFailure? error;

  const QuickScanState({
    this.step = QuickScanStep.checkingConsent,
    this.consentVerified = false,
    this.heightCm,
    this.weightKg,
    this.targetSetId,
    this.targetName,
    this.targetRelationship,
    this.targetGender,
    this.hasFrontPhoto = false,
    this.hasSidePhoto = false,
    this.frontPreviewBytes,
    this.sidePreviewBytes,
    this.submittingConsent = false,
    this.statusMessage,
    this.result,
    this.error,
  });

  bool get canSubmitScan =>
      heightCm != null &&
      heightCm! >= 60 &&
      heightCm! <= 250 &&
      hasFrontPhoto &&
      hasSidePhoto;

  QuickScanState copyWith({
    QuickScanStep? step,
    bool? consentVerified,
    double? heightCm,
    bool clearHeight = false,
    double? weightKg,
    bool clearWeight = false,
    String? targetSetId,
    bool clearTargetSetId = false,
    String? targetName,
    bool clearTargetName = false,
    MeasurementRelationship? targetRelationship,
    bool clearTargetRelationship = false,
    Gender? targetGender,
    bool clearTargetGender = false,
    bool? hasFrontPhoto,
    bool? hasSidePhoto,
    Uint8List? frontPreviewBytes,
    bool clearFrontPreview = false,
    Uint8List? sidePreviewBytes,
    bool clearSidePreview = false,
    bool? submittingConsent,
    String? statusMessage,
    bool clearStatusMessage = false,
    ScanResult? result,
    bool clearResult = false,
    AppFailure? error,
    bool clearError = false,
  }) {
    return QuickScanState(
      step: step ?? this.step,
      consentVerified: consentVerified ?? this.consentVerified,
      heightCm: clearHeight ? null : (heightCm ?? this.heightCm),
      weightKg: clearWeight ? null : (weightKg ?? this.weightKg),
      targetSetId: clearTargetSetId ? null : (targetSetId ?? this.targetSetId),
      targetName: clearTargetName ? null : (targetName ?? this.targetName),
      targetRelationship: clearTargetRelationship
          ? null
          : (targetRelationship ?? this.targetRelationship),
      targetGender:
          clearTargetGender ? null : (targetGender ?? this.targetGender),
      hasFrontPhoto: hasFrontPhoto ?? this.hasFrontPhoto,
      hasSidePhoto: hasSidePhoto ?? this.hasSidePhoto,
      frontPreviewBytes: clearFrontPreview
          ? null
          : (frontPreviewBytes ?? this.frontPreviewBytes),
      sidePreviewBytes: clearSidePreview
          ? null
          : (sidePreviewBytes ?? this.sidePreviewBytes),
      submittingConsent: submittingConsent ?? this.submittingConsent,
      statusMessage:
          clearStatusMessage ? null : (statusMessage ?? this.statusMessage),
      result: clearResult ? null : (result ?? this.result),
      error: clearError ? null : (error ?? this.error),
    );
  }
}

class QuickScanController extends StateNotifier<QuickScanState> {
  final ScanRepository _scanRepo;
  final Duration _pollInterval;
  final int _maxPollAttempts;
  final ClientErrorReporter? _errorReporter;
  final String? _userEmail;

  CapturedScanPhoto? _frontPhoto;
  CapturedScanPhoto? _sidePhoto;
  bool _cancelled = false;

  QuickScanController({
    required ScanRepository scanRepository,
    required Duration pollInterval,
    required int maxPollAttempts,
    ClientErrorReporter? errorReporter,
    String? userEmail,
  })  : _scanRepo = scanRepository,
        _pollInterval = pollInterval,
        _maxPollAttempts = maxPollAttempts,
        _errorReporter = errorReporter,
        _userEmail = userEmail,
        super(const QuickScanState()) {
    checkConsent();
  }

  Future<void> checkConsent() async {
    state = state.copyWith(
      step: QuickScanStep.checkingConsent,
      clearError: true,
    );
    try {
      final hasConsent = await _scanRepo.hasCurrentBodyScanConsent();
      if (!mounted) return;
      state = state.copyWith(
        step: hasConsent
            ? QuickScanStep.detailsAndCapture
            : QuickScanStep.needsConsent,
        consentVerified: hasConsent,
        clearError: true,
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      state = state.copyWith(
        step: QuickScanStep.failed,
        error: failure,
      );
    } catch (_) {
      if (!mounted) return;
      state = state.copyWith(
        step: QuickScanStep.failed,
        error: const UnknownFailure(),
      );
    }
  }

  Future<bool> grantConsent() async {
    state = state.copyWith(submittingConsent: true, clearError: true);
    try {
      await _scanRepo.grantBodyScanConsent();
      if (!mounted) return false;
      state = state.copyWith(
        step: QuickScanStep.detailsAndCapture,
        consentVerified: true,
        submittingConsent: false,
        clearError: true,
      );
      return true;
    } on AppFailure catch (failure) {
      if (!mounted) return false;
      state = state.copyWith(
        submittingConsent: false,
        error: failure,
      );
      return false;
    } catch (_) {
      if (!mounted) return false;
      state = state.copyWith(
        submittingConsent: false,
        error: const UnknownFailure(),
      );
      return false;
    }
  }

  void setBodyMetrics({double? heightCm, double? weightKg}) {
    state = state.copyWith(
      heightCm: heightCm,
      clearHeight: heightCm == null,
      weightKg: weightKg,
      clearWeight: weightKg == null,
      clearError: true,
    );
  }

  void setTargetProfile({
    String? setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  }) {
    final trimmedId = setId?.trim();
    final trimmedName = name?.trim();
    state = state.copyWith(
      targetSetId: trimmedId,
      clearTargetSetId: trimmedId == null || trimmedId.isEmpty,
      targetName: trimmedName,
      clearTargetName: trimmedName == null || trimmedName.isEmpty,
      targetRelationship: relationship,
      clearTargetRelationship: relationship == null,
      targetGender: gender,
      clearTargetGender: gender == null,
      clearError: true,
    );
  }

  Future<void> setCapturedPhoto(CapturedScanPhoto photo) async {
    if (photo.isDeleted) {
      _errorReporter?.report(
        route: '/customer/measure/scan',
        errorType: 'CapturedPhotoDeleted',
        message: 'Captured ${photo.pose.name} photo was cleared before upload.',
        userEmail: _userEmail,
      );
      return;
    }
    Uint8List? previewBytes;
    try {
      previewBytes = Uint8List.fromList(await photo.readBytes());
    } catch (_) {
      previewBytes = null;
    }
    if (photo.pose == ScanPhotoPose.front) {
      await _frontPhoto?.deleteFromDevice();
      _frontPhoto = photo;
      if (mounted) {
        state = state.copyWith(
          hasFrontPhoto: true,
          frontPreviewBytes: previewBytes,
          clearFrontPreview: previewBytes == null,
          clearError: true,
        );
      }
    } else {
      await _sidePhoto?.deleteFromDevice();
      _sidePhoto = photo;
      if (mounted) {
        state = state.copyWith(
          hasSidePhoto: true,
          sidePreviewBytes: previewBytes,
          clearSidePreview: previewBytes == null,
          clearError: true,
        );
      }
    }
  }

  Future<void> clearPhoto(ScanPhotoPose pose) async {
    if (pose == ScanPhotoPose.front) {
      await _frontPhoto?.deleteFromDevice();
      _frontPhoto = null;
      if (mounted) {
        state = state.copyWith(hasFrontPhoto: false, clearFrontPreview: true);
      }
    } else {
      await _sidePhoto?.deleteFromDevice();
      _sidePhoto = null;
      if (mounted) {
        state = state.copyWith(hasSidePhoto: false, clearSidePreview: true);
      }
    }
  }

  Future<void> submitScan() async {
    final heightCm = state.heightCm;
    final front = _frontPhoto;
    final side = _sidePhoto;

    if (heightCm == null || heightCm < 60 || heightCm > 250) {
      state = state.copyWith(
        error: const ValidationFailure(
          'Enter a valid height between 60 cm and 250 cm.',
        ),
      );
      return;
    }
    final isNewProfile = state.targetRelationship != null;
    if (isNewProfile && state.targetGender == null) {
      state = state.copyWith(
        error: const ValidationFailure(
          'Choose male or female for the new profile.',
        ),
      );
      return;
    }
    if (front == null || side == null) {
      state = state.copyWith(
        error: const ValidationFailure(
          'Please capture both your front and side photos to continue.',
        ),
      );
      return;
    }

    _cancelled = false;
    state = state.copyWith(
      step: QuickScanStep.uploading,
      statusMessage: 'Preparing encrypted upload…',
      clearError: true,
      clearResult: true,
    );

    try {
      final uploadUrls = await _scanRepo.createScan(
        heightCm: heightCm,
        weightKg: state.weightKg,
        targetSetId: state.targetSetId,
        targetName: state.targetName,
        targetRelationship: state.targetRelationship,
        targetGender: state.targetGender,
      );
      if (!mounted || _cancelled) return;

      state = state.copyWith(
        statusMessage: 'Uploading front and side photos…',
      );

      // Photos are uploaded and immediately deleted from the device in `finally`.
      _frontPhoto = null;
      _sidePhoto = null;
      await _scanRepo.uploadScanPhotosAndCleanUp(
        frontUploadUrl: uploadUrls.frontUploadUrl,
        sideUploadUrl: uploadUrls.sideUploadUrl,
        frontPhoto: front,
        sidePhoto: side,
      );
      if (!mounted || _cancelled) return;

      state = state.copyWith(
        hasFrontPhoto: false,
        hasSidePhoto: false,
        clearFrontPreview: true,
        clearSidePreview: true,
        step: QuickScanStep.processing,
        statusMessage: 'Estimating your measurements…',
      );

      await _scanRepo.dispatchScan(uploadUrls.scanId);
      if (!mounted || _cancelled) return;

      await _pollUntilComplete(uploadUrls.scanId);
    } on PreconditionRequiredFailure catch (failure) {
      // Backend enforces 428 if consent is missing or policy version bumped.
      await front.deleteFromDevice();
      await side.deleteFromDevice();
      _frontPhoto = null;
      _sidePhoto = null;
      if (!mounted) return;
      state = state.copyWith(
        step: QuickScanStep.needsConsent,
        consentVerified: false,
        hasFrontPhoto: false,
        hasSidePhoto: false,
        clearFrontPreview: true,
        clearSidePreview: true,
        error: failure,
      );
    } on AppFailure catch (failure) {
      _errorReporter?.report(
        route: '/customer/measure/scan',
        errorType: failure.errorCode,
        message: failure.message,
        statusCode: failure.statusCode,
        userEmail: _userEmail,
      );
      await front.deleteFromDevice();
      await side.deleteFromDevice();
      _frontPhoto = null;
      _sidePhoto = null;
      if (!mounted) return;
      state = state.copyWith(
        step: QuickScanStep.failed,
        hasFrontPhoto: false,
        hasSidePhoto: false,
        clearFrontPreview: true,
        clearSidePreview: true,
        error: failure,
      );
    } catch (e) {
      _errorReporter?.report(
        route: '/customer/measure/scan',
        errorType: 'QuickScanUnexpectedError',
        message: e.toString(),
        userEmail: _userEmail,
      );
      await front.deleteFromDevice();
      await side.deleteFromDevice();
      _frontPhoto = null;
      _sidePhoto = null;
      if (!mounted) return;
      state = state.copyWith(
        step: QuickScanStep.failed,
        hasFrontPhoto: false,
        hasSidePhoto: false,
        clearFrontPreview: true,
        clearSidePreview: true,
        error: const UnknownFailure(),
      );
    }
  }

  Future<void> _pollUntilComplete(String scanId) async {
    const maxConsecutiveNetworkErrors = 3;
    var consecutiveNetworkErrors = 0;

    for (var attempt = 0; attempt < _maxPollAttempts; attempt++) {
      if (!mounted || _cancelled) return;
      ScanResult scan;
      try {
        scan = await _scanRepo.getScan(scanId);
        consecutiveNetworkErrors = 0;
      } on NetworkFailure catch (failure) {
        if (!mounted || _cancelled) return;
        consecutiveNetworkErrors++;
        if (consecutiveNetworkErrors >= maxConsecutiveNetworkErrors ||
            attempt == _maxPollAttempts - 1) {
          state = state.copyWith(
            step: QuickScanStep.failed,
            error: failure,
          );
          return;
        }
        await Future<void>.delayed(_pollInterval);
        continue;
      }
      if (!mounted || _cancelled) return;

      if (scan.isCompleted) {
        state = state.copyWith(
          step: QuickScanStep.completed,
          result: scan,
          clearStatusMessage: true,
          clearError: true,
        );
        return;
      }

      if (scan.isFailed) {
        state = state.copyWith(
          step: QuickScanStep.failed,
          result: scan,
          error: ServerFailure(
            scan.errorMessage ??
                'We could not estimate measurements from this scan. Please retake your photos or enter measurements manually.',
          ),
        );
        return;
      }

      await Future<void>.delayed(_pollInterval);
    }

    if (!mounted || _cancelled) return;
    state = state.copyWith(
      step: QuickScanStep.failed,
      error: const ServerFailure(
        'Your scan is still processing. Check Scan History on the Measure tab in a moment.',
      ),
    );
  }

  Future<void> restartCapture() async {
    await _cleanupPhotos();
    if (!mounted) return;
    if (!state.consentVerified) {
      await checkConsent();
      return;
    }
    state = state.copyWith(
      step: QuickScanStep.detailsAndCapture,
      hasFrontPhoto: false,
      hasSidePhoto: false,
      clearFrontPreview: true,
      clearSidePreview: true,
      clearResult: true,
      clearError: true,
      clearStatusMessage: true,
    );
  }

  Future<void> _cleanupPhotos() async {
    await _frontPhoto?.deleteFromDevice();
    await _sidePhoto?.deleteFromDevice();
    _frontPhoto = null;
    _sidePhoto = null;
  }

  @override
  void dispose() {
    _cancelled = true;
    unawaited(_cleanupPhotos());
    super.dispose();
  }
}

final quickScanControllerProvider =
    StateNotifierProvider.autoDispose<QuickScanController, QuickScanState>(
  (ref) {
    // Only the email: any other sign-in state change would restart a running scan.
    final userEmail = ref.watch(
      authControllerProvider.select((auth) => auth.session?.email),
    );
    return QuickScanController(
      scanRepository: ref.watch(scanRepositoryProvider),
      pollInterval: ref.watch(scanPollIntervalProvider),
      maxPollAttempts: ref.watch(scanMaxPollAttemptsProvider),
      errorReporter: ref.watch(clientErrorReporterProvider),
      userEmail: userEmail,
    );
  },
);
