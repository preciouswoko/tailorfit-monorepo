import 'dart:typed_data';

import 'package:camera/camera.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../premium/domain/entities/premium_entities.dart';
import '../../../premium/presentation/state/premium_providers.dart';
import '../../../premium/presentation/widgets/scan_quota_banner.dart';
import '../../../premium/presentation/widgets/scan_quota_limit_sheet.dart';
import '../../domain/entities/measurement_entities.dart';
import '../../domain/services/scan_photo_capture_service.dart';
import '../state/measure_providers.dart';
import '../widgets/body_scan_consent_sheet.dart';
import '../widgets/estimate_badge.dart';
import '../widgets/measurement_body_report_card.dart';
import '../widgets/scan_consistency_widgets.dart';
import '../widgets/scan_fitted_clothes_tip.dart';
import '../widgets/unit_toggle.dart';
import 'full_screen_scan_camera_page.dart';
import '../../../../shared/entities/gender.dart';
import '../../../../shared/widgets/gender_selector.dart';
import '../../../account/presentation/state/account_provider.dart';

class QuickScanPage extends ConsumerStatefulWidget {
  final MeasurementSetSummary? initialTargetSet;

  const QuickScanPage({super.key, this.initialTargetSet});

  @override
  ConsumerState<QuickScanPage> createState() => _QuickScanPageState();
}

class _QuickScanPageState extends ConsumerState<QuickScanPage> {
  final _heightController = TextEditingController();
  final _heightFeetController = TextEditingController();
  final _heightInchesController = TextEditingController();
  final _weightController = TextEditingController();
  final _newProfileNameController = TextEditingController();

  bool _creatingNewProfile = false;
  String? _selectedTargetSetId;
  MeasurementRelationship _newProfileRelationship =
      MeasurementRelationship.spouse;
  Gender? _newProfileGender;
  bool _initialTargetApplied = false;
  bool _isSeatedAdaptiveMode = false;

  CameraController? _cameraController;
  List<CameraDescription> _availableCameras = const [];
  CameraDescription? _activeCamera;
  bool _cameraInitializing = false;
  bool _cameraAttempted = false;
  bool _capturing = false;
  String? _cameraNotice;
  int _selfTimerSeconds = 0;
  int _countdown = 0;

  Future<void> _ensureCameraForCapture() async {
    if (_cameraAttempted || _cameraInitializing || _cameraController != null) {
      return;
    }
    _cameraAttempted = true;
    setState(() => _cameraInitializing = true);
    try {
      final cameras = await availableCameras();
      if (!mounted) return;
      _availableCameras = cameras;
      if (cameras.isEmpty) {
        setState(() {
          _cameraInitializing = false;
          _cameraNotice = 'No live camera preview detected on this device.';
        });
        return;
      }
      // Default to the front camera so a customer can frame a full-body selfie.
      final chosen = _pickCamera(cameras, CameraLensDirection.front);
      await _initializeController(chosen);
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _cameraInitializing = false;
        _cameraNotice =
            'Camera preview unavailable right now. Ensure camera permission is granted.';
      });
    }
  }

  CameraDescription _pickCamera(
    List<CameraDescription> cameras,
    CameraLensDirection preferred,
  ) {
    return cameras.firstWhere(
      (c) => c.lensDirection == preferred,
      orElse: () => cameras.first,
    );
  }

  Future<void> _initializeController(CameraDescription chosen) async {
    final previous = _cameraController;
    _cameraController = null;
    CameraController? controller;
    try {
      await previous?.dispose();
      controller = CameraController(
        chosen,
        ResolutionPreset.medium,
        enableAudio: false,
        imageFormatGroup: ImageFormatGroup.jpeg,
      );
      await controller.initialize();
      if (!mounted) {
        await controller.dispose();
        return;
      }
      setState(() {
        _activeCamera = chosen;
        _cameraController = controller;
        _cameraInitializing = false;
        _cameraNotice = null;
      });
    } catch (_) {
      await controller?.dispose();
      if (!mounted) return;
      setState(() {
        _cameraInitializing = false;
        _cameraNotice =
            'Camera preview unavailable right now. Ensure camera permission is granted.';
      });
    }
  }

  bool get _canSwitchCamera => _availableCameras
      .any((c) => c.lensDirection != _activeCamera?.lensDirection);

  Future<void> _switchCamera() async {
    if (_cameraInitializing || _capturing || !_canSwitchCamera) return;
    final current = _activeCamera?.lensDirection;
    final next = _availableCameras.firstWhere(
      (c) => c.lensDirection != current,
      orElse: () => _availableCameras.first,
    );
    setState(() => _cameraInitializing = true);
    await _initializeController(next);
  }

  Future<void> _releaseCamera() async {
    final controller = _cameraController;
    _cameraController = null;
    _activeCamera = null;
    _cameraAttempted = false;
    _countdown = 0;
    await controller?.dispose();
  }

  @override
  void initState() {
    super.initState();
    final initial = widget.initialTargetSet;
    if (initial != null) {
      _selectedTargetSetId = initial.setId;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (!mounted) return;
        _initialTargetApplied = true;
        ref.read(quickScanControllerProvider.notifier).setTargetProfile(
              setId: initial.setId,
            );
      });
    }
  }

  Gender? _effectiveNewProfileGender(Gender? accountGender) =>
      _newProfileGender ??
      (_newProfileRelationship == MeasurementRelationship.self
          ? accountGender
          : null);

  void _syncTargetProfile() {
    final notifier = ref.read(quickScanControllerProvider.notifier);
    if (_creatingNewProfile) {
      final rawName = _newProfileNameController.text.trim();
      notifier.setTargetProfile(
        name: rawName.isEmpty ? _newProfileRelationship.defaultName : rawName,
        relationship: _newProfileRelationship,
        gender: _effectiveNewProfileGender(ref.read(accountGenderProvider)),
      );
    } else {
      notifier.setTargetProfile(setId: _selectedTargetSetId);
    }
  }

  @override
  void dispose() {
    _heightController.dispose();
    _heightFeetController.dispose();
    _heightInchesController.dispose();
    _weightController.dispose();
    _newProfileNameController.dispose();
    _cameraController?.dispose();
    super.dispose();
  }

  void _syncBodyMetrics(MeasurementUnit unit) {
    double? heightCm;
    if (unit == MeasurementUnit.cm) {
      final parsedHeight = double.tryParse(_heightController.text.trim());
      if (parsedHeight != null && parsedHeight > 0) {
        heightCm = parsedHeight;
      }
    } else {
      final rawFeet = _heightFeetController.text.trim();
      final rawInches = _heightInchesController.text.trim();
      final feet = rawFeet.isEmpty ? 0.0 : double.tryParse(rawFeet);
      final inches = rawInches.isEmpty ? 0.0 : double.tryParse(rawInches);
      if ((rawFeet.isNotEmpty || rawInches.isNotEmpty) &&
          feet != null &&
          inches != null &&
          feet >= 0 &&
          inches >= 0) {
        final totalInches = (feet * 12) + inches;
        if (totalInches > 0) {
          heightCm = unit.toCm(totalInches);
        }
      }
    }

    final rawWeight = _weightController.text.trim();
    final parsedWeight = double.tryParse(rawWeight);
    final weightKg =
        parsedWeight != null && parsedWeight > 0 ? parsedWeight : null;

    ref.read(quickScanControllerProvider.notifier).setBodyMetrics(
          heightCm: heightCm,
          weightKg: weightKg,
        );
  }

  void _handleUnitChange(MeasurementUnit current, MeasurementUnit next) {
    if (current == next) return;
    if (current == MeasurementUnit.cm && next == MeasurementUnit.inches) {
      final cm = double.tryParse(_heightController.text.trim());
      if (cm != null && cm > 0) {
        final totalInches = cm / 2.54;
        final feet = totalInches ~/ 12;
        final remInches = totalInches - (feet * 12);
        _heightFeetController.text = '$feet';
        _heightInchesController.text = remInches.toStringAsFixed(1);
      }
    } else if (current == MeasurementUnit.inches && next == MeasurementUnit.cm) {
      final feet = double.tryParse(_heightFeetController.text.trim()) ?? 0;
      final inches = double.tryParse(_heightInchesController.text.trim()) ?? 0;
      final totalInches = (feet * 12) + inches;
      if (totalInches > 0) {
        _heightController.text = next.formatForInput(totalInches * 2.54);
      }
    }
    ref.read(measurementUnitProvider.notifier).state = next;
    _syncBodyMetrics(next);
  }

  Future<void> _capturePose(ScanPhotoPose pose) async {
    if (_capturing) return;
    setState(() => _capturing = true);
    try {
      if (_selfTimerSeconds > 0) {
        for (var remaining = _selfTimerSeconds; remaining > 0; remaining--) {
          if (!mounted) return;
          setState(() => _countdown = remaining);
          await Future<void>.delayed(const Duration(seconds: 1));
        }
        if (!mounted) return;
        setState(() => _countdown = 0);
      }
      final captureService = ref.read(scanPhotoCaptureServiceProvider);
      final photo = await captureService.capturePhoto(
        pose: pose,
        controller: _cameraController,
      );
      if (!mounted) {
        await photo.deleteFromDevice();
        return;
      }
      await ref
          .read(quickScanControllerProvider.notifier)
          .setCapturedPhoto(photo);
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.toString())),
      );
    } finally {
      if (mounted) {
        setState(() {
          _capturing = false;
          _countdown = 0;
        });
      }
    }
  }

  Future<void> _openGuidedCameraStudio(QuickScanState state) async {
    final initialPose =
        !state.hasFrontPhoto ? ScanPhotoPose.front : ScanPhotoPose.side;
    await _releaseCamera();
    if (!mounted) return;
    final result = await Navigator.of(context).push<GuidedCameraStudioResult>(
      MaterialPageRoute(
        fullscreenDialog: true,
        builder: (_) => FullScreenScanCameraPage(
          initialPose: initialPose,
          hasFrontAlready: state.hasFrontPhoto,
          hasSideAlready: state.hasSidePhoto,
          isSeatedMode: _isSeatedAdaptiveMode,
        ),
      ),
    );
    if (!mounted) {
      await result?.frontPhoto?.deleteFromDevice();
      await result?.sidePhoto?.deleteFromDevice();
      return;
    }
    if (result != null) {
      final notifier = ref.read(quickScanControllerProvider.notifier);
      if (result.frontPhoto != null) {
        await notifier.setCapturedPhoto(result.frontPhoto!);
      }
      if (result.sidePhoto != null) {
        await notifier.setCapturedPhoto(result.sidePhoto!);
      }
    }
    if (mounted) {
      _cameraAttempted = false;
      await _ensureCameraForCapture();
    }
  }

  Future<void> _openManualEntryFromLimit() async {
    await context.push('/customer/measure/manual');
    if (mounted) context.pop(true);
  }

  Future<void> _openPremiumFromLimit() async {
    await context.push('/customer/premium');
    if (!mounted) return;
    await Future.wait([
      ref.read(premiumStatusProvider.notifier).refresh(silent: true),
      ref.read(scanQuotaProvider.notifier).refresh(silent: true),
    ]);
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(quickScanControllerProvider);
    final unit = ref.watch(measurementUnitProvider);
    final quota = ref.watch(scanQuotaProvider).valueOrNull;
    final savedSets =
        ref.watch(measurementSetsProvider).valueOrNull ?? const [];
    final premiumAvailable =
        ref.watch(premiumStatusProvider).valueOrNull?.available ?? false;

    if (!_initialTargetApplied &&
        !_creatingNewProfile &&
        _selectedTargetSetId == null &&
        savedSets.isNotEmpty) {
      _initialTargetApplied = true;
      _selectedTargetSetId = savedSets.first.setId;
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _syncTargetProfile();
      });
    }

    ref.listen<QuickScanState>(quickScanControllerProvider, (prev, next) {
      final becameFailed = prev?.step != QuickScanStep.failed &&
          next.step == QuickScanStep.failed;
      final becameCompleted = prev?.step != QuickScanStep.completed &&
          next.step == QuickScanStep.completed;

      if (becameFailed || becameCompleted) {
        // Failed scans give their slot back; completed scans consume one.
        ref.read(scanQuotaProvider.notifier).refresh(silent: true);
      }

      if (becameFailed && next.error is PaymentRequiredFailure) {
        ref.read(premiumStatusProvider.notifier).refresh(silent: true);
      }
    });

    // Only request camera access once current NDPA consent is verified and capture begins.
    if (state.step == QuickScanStep.detailsAndCapture && !_cameraAttempted) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _ensureCameraForCapture();
      });
    } else if (state.step != QuickScanStep.detailsAndCapture &&
        _cameraController != null) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _releaseCamera();
      });
    }

    return Scaffold(
      appBar: AppBar(
        title: const Text('Quick Scan (Estimate)'),
        actions: [
          Padding(
            padding: const EdgeInsets.only(right: 12),
            child: Center(
              child: MeasurementUnitToggle(
                unit: unit,
                onChanged: (next) => _handleUnitChange(unit, next),
              ),
            ),
          ),
        ],
      ),
      body: switch (state.step) {
        QuickScanStep.checkingConsent => const RingTLoadingView(
            message: 'Checking privacy consent…',
          ),
        QuickScanStep.needsConsent => BodyScanConsentView(
            submitting: state.submittingConsent,
            errorMessage: state.error?.message,
            onAccept: () async {
              final granted = await ref
                  .read(quickScanControllerProvider.notifier)
                  .grantConsent();
              if (granted && mounted) {
                ref.invalidate(hasBodyScanConsentProvider);
              }
            },
            onDecline: () => context.pop(false),
          ),
        QuickScanStep.detailsAndCapture => _CaptureBody(
            state: state,
            unit: unit,
            quota: quota,
            savedSets: savedSets,
            creatingNewProfile: _creatingNewProfile,
            selectedTargetSetId: _selectedTargetSetId,
            newProfileRelationship: _newProfileRelationship,
            newProfileNameController: _newProfileNameController,
            onSelectExistingTarget: (setId) {
              setState(() {
                _creatingNewProfile = false;
                _selectedTargetSetId = setId;
              });
              _syncTargetProfile();
            },
            onSelectNewProfile: () {
              setState(() {
                _creatingNewProfile = true;
                _selectedTargetSetId = null;
              });
              _syncTargetProfile();
            },
            onNewProfileRelationshipChanged: (rel) {
              setState(() {
                _newProfileRelationship = rel;
                _newProfileGender = null;
              });
              _syncTargetProfile();
            },
            newProfileGender:
                _effectiveNewProfileGender(ref.watch(accountGenderProvider)),
            onNewProfileGenderChanged: (gender) {
              setState(() => _newProfileGender = gender);
              _syncTargetProfile();
            },
            onNewProfileNameChanged: _syncTargetProfile,
            isSeatedAdaptiveMode: _isSeatedAdaptiveMode,
            onScanModeChanged: (seated) =>
                setState(() => _isSeatedAdaptiveMode = seated),
            premiumAvailable: premiumAvailable,
            onUpgrade: premiumAvailable ? _openPremiumFromLimit : null,
            onEnterManually: _openManualEntryFromLimit,
            heightController: _heightController,
            heightFeetController: _heightFeetController,
            heightInchesController: _heightInchesController,
            weightController: _weightController,
            cameraController: _cameraController,
            cameraInitializing: _cameraInitializing,
            cameraNotice: _cameraNotice,
            canSwitchCamera: _canSwitchCamera,
            onSwitchCamera: _switchCamera,
            selfTimerSeconds: _selfTimerSeconds,
            onSelfTimerChanged: (seconds) =>
                setState(() => _selfTimerSeconds = seconds),
            countdown: _countdown,
            capturing: _capturing,
            onMetricsChanged: () => _syncBodyMetrics(unit),
            onCaptureFront: () => _capturePose(ScanPhotoPose.front),
            onCaptureSide: () => _capturePose(ScanPhotoPose.side),
            onOpenCameraStudio: () => _openGuidedCameraStudio(state),
            onSubmit: () {
              _syncTargetProfile();
              _syncBodyMetrics(unit);
              ref.read(quickScanControllerProvider.notifier).submitScan();
            },
          ),
        QuickScanStep.uploading || QuickScanStep.processing => RingTLoadingView(
            message: state.statusMessage ?? 'Estimating your measurements…',
          ),
        QuickScanStep.completed => _ScanResultView(
            result: state.result!,
            unit: unit,
            onDone: () {
              ref.invalidate(measurementSetsProvider);
              ref.invalidate(myScansProvider);
              context.pop(true);
            },
            onRetake: () =>
                ref.read(quickScanControllerProvider.notifier).restartCapture(),
            onRefineManually: () async {
              ref.invalidate(measurementSetsProvider);
              ref.invalidate(myScansProvider);
              final sets = await ref
                  .read(measurementRepositoryProvider)
                  .getSets()
                  .catchError((_) => const <MeasurementSetSummary>[]);
              if (!context.mounted) return;
              final existing = sets.isNotEmpty ? sets.first : null;
              await context.push(
                '/customer/measure/manual',
                extra: existing,
              );
              if (context.mounted) context.pop(true);
            },
          ),
        QuickScanStep.failed => state.error is PaymentRequiredFailure
            ? ListView(
                padding: const EdgeInsets.all(20),
                children: [
                  ScanQuotaLimitCard(
                    resetsAtUtc: quota?.resetsAtUtc,
                    premiumAvailable: premiumAvailable,
                    onUpgrade: premiumAvailable ? _openPremiumFromLimit : null,
                    onEnterManually: _openManualEntryFromLimit,
                  ),
                ],
              )
            : ErrorStateView(
                error: state.error ??
                    const UnknownFailure(
                      'Quick Scan could not complete. Please try again or enter your measurements manually.',
                    ),
                onRetry: () => ref
                    .read(quickScanControllerProvider.notifier)
                    .restartCapture(),
              ),
      },
    );
  }
}

class _CaptureBody extends StatelessWidget {
  final QuickScanState state;
  final MeasurementUnit unit;
  final ScanQuota? quota;
  final bool premiumAvailable;
  final List<MeasurementSetSummary> savedSets;
  final bool creatingNewProfile;
  final String? selectedTargetSetId;
  final MeasurementRelationship newProfileRelationship;
  final TextEditingController newProfileNameController;
  final ValueChanged<String> onSelectExistingTarget;
  final VoidCallback onSelectNewProfile;
  final ValueChanged<MeasurementRelationship> onNewProfileRelationshipChanged;
  final Gender? newProfileGender;
  final ValueChanged<Gender> onNewProfileGenderChanged;
  final VoidCallback onNewProfileNameChanged;
  final bool isSeatedAdaptiveMode;
  final ValueChanged<bool> onScanModeChanged;
  final VoidCallback? onUpgrade;
  final VoidCallback onEnterManually;
  final TextEditingController heightController;
  final TextEditingController heightFeetController;
  final TextEditingController heightInchesController;
  final TextEditingController weightController;
  final CameraController? cameraController;
  final bool cameraInitializing;
  final String? cameraNotice;
  final bool canSwitchCamera;
  final VoidCallback onSwitchCamera;
  final int selfTimerSeconds;
  final ValueChanged<int> onSelfTimerChanged;
  final int countdown;
  final bool capturing;
  final VoidCallback onMetricsChanged;
  final VoidCallback onCaptureFront;
  final VoidCallback onCaptureSide;
  final VoidCallback onOpenCameraStudio;
  final VoidCallback onSubmit;

  const _CaptureBody({
    required this.state,
    required this.unit,
    this.quota,
    required this.savedSets,
    required this.creatingNewProfile,
    required this.selectedTargetSetId,
    required this.newProfileRelationship,
    required this.newProfileNameController,
    required this.onSelectExistingTarget,
    required this.onSelectNewProfile,
    required this.onNewProfileRelationshipChanged,
    required this.newProfileGender,
    required this.onNewProfileGenderChanged,
    required this.onNewProfileNameChanged,
    required this.isSeatedAdaptiveMode,
    required this.onScanModeChanged,
    required this.premiumAvailable,
    required this.onUpgrade,
    required this.onEnterManually,
    required this.heightController,
    required this.heightFeetController,
    required this.heightInchesController,
    required this.weightController,
    required this.cameraController,
    required this.cameraInitializing,
    required this.cameraNotice,
    required this.canSwitchCamera,
    required this.onSwitchCamera,
    required this.selfTimerSeconds,
    required this.onSelfTimerChanged,
    required this.countdown,
    required this.capturing,
    required this.onMetricsChanged,
    required this.onCaptureFront,
    required this.onCaptureSide,
    required this.onOpenCameraStudio,
    required this.onSubmit,
  });

  @override
  Widget build(BuildContext context) {
    final nextPose = !state.hasFrontPhoto
        ? ScanPhotoPose.front
        : (!state.hasSidePhoto ? ScanPhotoPose.side : null);
    final quotaExhausted = quota?.isExhausted ?? false;

    return SingleChildScrollView(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
        if (quota != null) ...[
          ScanQuotaLine(quota: quota!),
          const SizedBox(height: 12),
        ],
        if (quotaExhausted) ...[
          ScanQuotaLimitCard(
            resetsAtUtc: quota!.resetsAtUtc,
            premiumAvailable: premiumAvailable,
            onUpgrade: onUpgrade,
            onEnterManually: onEnterManually,
          ),
          const SizedBox(height: 12),
        ],
        const EstimateDisclaimerBanner(),
        const SizedBox(height: 16),
        Card(
          key: const Key('scan_target_card'),
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Who are you scanning?',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 4),
                Text(
                  'Save this scan to your own profile or create one for a spouse, child, or parent.',
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.muted,
                  ),
                ),
                const SizedBox(height: 10),
                Wrap(
                  spacing: 8,
                  runSpacing: 8,
                  children: [
                    for (final s in savedSets)
                      ChoiceChip(
                        key: Key('scan_target_set_${s.setId}'),
                        selected: !creatingNewProfile &&
                            selectedTargetSetId == s.setId,
                        selectedColor: AppColors.oxblood,
                        backgroundColor: AppColors.ivory,
                        label: Text(
                          '${s.name} (${s.relationship.label})',
                          style: AppTextStyles.label(
                            fontSize: 12.5,
                            color: (!creatingNewProfile &&
                                    selectedTargetSetId == s.setId)
                                ? AppColors.ivory
                                : AppColors.ink,
                          ),
                        ),
                        onSelected: (_) => onSelectExistingTarget(s.setId),
                      ),
                    ChoiceChip(
                      key: const Key('scan_target_new_family'),
                      selected: creatingNewProfile,
                      selectedColor: AppColors.oxblood,
                      backgroundColor: AppColors.ivory,
                      label: Text(
                        '+ New family profile',
                        style: AppTextStyles.label(
                          fontSize: 12.5,
                          color: creatingNewProfile
                              ? AppColors.ivory
                              : AppColors.oxblood,
                        ),
                      ),
                      onSelected: (_) => onSelectNewProfile(),
                    ),
                  ],
                ),
                if (creatingNewProfile) ...[
                  const SizedBox(height: 12),
                  Wrap(
                    spacing: 8,
                    runSpacing: 6,
                    children: [
                      for (final rel in MeasurementRelationship.values)
                        ChoiceChip(
                          key: Key('scan_new_rel_${rel.apiValue}'),
                          selected: newProfileRelationship == rel,
                          selectedColor: AppColors.oxblood,
                          backgroundColor: AppColors.ivory,
                          label: Text(
                            rel.label,
                            style: AppTextStyles.label(
                              fontSize: 12,
                              color: newProfileRelationship == rel
                                  ? AppColors.ivory
                                  : AppColors.ink,
                            ),
                          ),
                          onSelected: (_) =>
                              onNewProfileRelationshipChanged(rel),
                        ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  GenderSelector(
                    keyPrefix: 'scan_new_gender',
                    label: 'Male or female?',
                    value: newProfileGender,
                    onChanged: onNewProfileGenderChanged,
                  ),
                  const SizedBox(height: 12),
                  TextField(
                    key: const Key('scan_new_profile_name_field'),
                    controller: newProfileNameController,
                    maxLength: 60,
                    onChanged: (_) => onNewProfileNameChanged(),
                    decoration: InputDecoration(
                      labelText: 'Profile Name (optional)',
                      hintText: newProfileRelationship.defaultName,
                    ),
                  ),
                ],
              ],
            ),
          ),
        ),
        const SizedBox(height: 16),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  unit == MeasurementUnit.cm
                      ? '1. Height (60–250 cm)'
                      : '1. Height (2 ft 0 in – 8 ft 2 in)',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 10),
                if (unit == MeasurementUnit.cm)
                  Row(
                    children: [
                      Expanded(
                        child: TextField(
                          key: const Key('scan_height_field'),
                          controller: heightController,
                          keyboardType: const TextInputType.numberWithOptions(
                            decimal: true,
                          ),
                          onChanged: (_) => onMetricsChanged(),
                          decoration: const InputDecoration(
                            labelText: 'Height (cm)',
                            hintText: '170',
                          ),
                        ),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: TextField(
                          key: const Key('scan_weight_field'),
                          controller: weightController,
                          keyboardType: const TextInputType.numberWithOptions(
                            decimal: true,
                          ),
                          onChanged: (_) => onMetricsChanged(),
                          decoration: const InputDecoration(
                            labelText: 'Weight (kg)',
                            hintText: 'Optional',
                          ),
                        ),
                      ),
                    ],
                  )
                else ...[
                  Row(
                    children: [
                      Expanded(
                        child: TextField(
                          key: const Key('scan_height_feet_field'),
                          controller: heightFeetController,
                          keyboardType: TextInputType.number,
                          onChanged: (_) => onMetricsChanged(),
                          decoration: const InputDecoration(
                            labelText: 'Feet (ft)',
                            hintText: '5',
                          ),
                        ),
                      ),
                      const SizedBox(width: 12),
                      Expanded(
                        child: TextField(
                          key: const Key('scan_height_inches_field'),
                          controller: heightInchesController,
                          keyboardType: const TextInputType.numberWithOptions(
                            decimal: true,
                          ),
                          onChanged: (_) => onMetricsChanged(),
                          decoration: const InputDecoration(
                            labelText: 'Inches (in)',
                            hintText: '8',
                          ),
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                  TextField(
                    key: const Key('scan_weight_field'),
                    controller: weightController,
                    keyboardType: const TextInputType.numberWithOptions(
                      decimal: true,
                    ),
                    onChanged: (_) => onMetricsChanged(),
                    decoration: const InputDecoration(
                      labelText: 'Weight (kg, optional)',
                      hintText: '70',
                    ),
                  ),
                ],
                const SizedBox(height: 6),
                Text(
                  'Weight is optional. Adding it makes your estimate more accurate.',
                  style: AppTextStyles.body(
                    fontSize: 12.5,
                    color: AppColors.muted,
                  ),
                ),
                if (state.heightCm != null) ...[
                  const SizedBox(height: 8),
                  if (state.heightCm! < 60 || state.heightCm! > 250)
                    Text(
                      unit == MeasurementUnit.cm
                          ? 'Height must be between 60 cm and 250 cm.'
                          : 'Height must be between 2 ft 0 in and 8 ft 2 in (currently ${state.heightCm!.toStringAsFixed(1)} cm).',
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.error,
                      ),
                    )
                  else ...[
                    Builder(
                      builder: (_) {
                        final totalInches = state.heightCm! / 2.54;
                        final feet = totalInches ~/ 12;
                        final remInches = totalInches - (feet * 12);
                        final readout = unit == MeasurementUnit.inches
                            ? 'Converted height: ${state.heightCm!.toStringAsFixed(1)} cm (${totalInches.toStringAsFixed(1)} in total)'
                            : 'Converted height: $feet ft ${remInches.toStringAsFixed(1)} in (${totalInches.toStringAsFixed(1)} in total)';
                        return Text(
                          readout,
                          key: const Key('scan_converted_height_text'),
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.success,
                          ),
                        );
                      },
                    ),
                  ],
                ],
              ],
            ),
          ),
        ),
        const SizedBox(height: 16),
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '2. Front & Side Photos',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    Expanded(
                      child: ChoiceChip(
                        key: const Key('scan_mode_normal'),
                        selected: !isSeatedAdaptiveMode,
                        selectedColor: AppColors.oxblood,
                        backgroundColor: AppColors.ivory,
                        label: Center(
                          child: Text(
                            'Normal Standing',
                            style: AppTextStyles.label(
                              fontSize: 12,
                              color: !isSeatedAdaptiveMode
                                  ? AppColors.champagne
                                  : AppColors.ink,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                        onSelected: (_) => onScanModeChanged(false),
                        visualDensity: VisualDensity.compact,
                      ),
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: ChoiceChip(
                        key: const Key('scan_mode_seated_adaptive'),
                        selected: isSeatedAdaptiveMode,
                        selectedColor: AppColors.oxblood,
                        backgroundColor: AppColors.ivory,
                        label: Center(
                          child: Text(
                            'Seated / Adaptive',
                            style: AppTextStyles.label(
                              fontSize: 12,
                              color: isSeatedAdaptiveMode
                                  ? AppColors.champagne
                                  : AppColors.ink,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                        onSelected: (_) => onScanModeChanged(true),
                        visualDensity: VisualDensity.compact,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 8),
                Row(
                  children: [
                    _StepPill(
                      number: '1',
                      label: 'Front Photo',
                      done: state.hasFrontPhoto,
                      active: nextPose == ScanPhotoPose.front,
                    ),
                    const SizedBox(width: 8),
                    _StepPill(
                      number: '2',
                      label: 'Side Photo',
                      done: state.hasSidePhoto,
                      active: nextPose == ScanPhotoPose.side,
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                const ScanFittedClothesTip(),
                const SizedBox(height: 10),
                Container(
                  key: const Key('scan_instructions_box'),
                  width: double.infinity,
                  padding: const EdgeInsets.symmetric(
                    horizontal: 12,
                    vertical: 8,
                  ),
                  decoration: BoxDecoration(
                    color: AppColors.champagne.withValues(alpha: 0.22),
                    borderRadius: BorderRadius.circular(10),
                    border: Border.all(
                      color: AppColors.gold.withValues(alpha: 0.5),
                    ),
                  ),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        nextPose == ScanPhotoPose.front
                            ? 'Step 1 of 2 — Front Photo'
                            : nextPose == ScanPhotoPose.side
                                ? 'Step 2 of 2 — Side Photo'
                                : 'Both photos captured — ready to estimate',
                        style: AppTextStyles.label(
                          fontSize: 12.5,
                          color: AppColors.oxblood,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        nextPose == ScanPhotoPose.front
                            ? (isSeatedAdaptiveMode
                                ? 'Seated / Adaptive: sit upright facing camera with head, shoulders & hips visible. Works for wheelchair & all body types.'
                                : 'Stand 2–3 m back facing camera, arms slightly out (no hands on hips), empty hands, hair off neck, feet hip-width apart, head to feet inside the guide.')
                            : nextPose == ScanPhotoPose.side
                                ? (isSeatedAdaptiveMode
                                    ? 'Seated / Adaptive: turn 90° sideways in your seat with head, shoulders & hips inside the guide.'
                                    : 'Turn 90° sideways, stand tall with heels together, head to feet inside the guide.')
                                : 'Review your previews below or tap Upload & Estimate Measurements.',
                        style: AppTextStyles.body(
                          fontSize: 12,
                          color: AppColors.ink,
                        ),
                      ),
                    ],
                  ),
                ),
                const SizedBox(height: 12),
                Center(
                  child: (cameraController != null &&
                          cameraController!.value.isInitialized)
                      ? ConstrainedBox(
                          constraints: const BoxConstraints(maxHeight: 500),
                          child: AspectRatio(
                            aspectRatio: 9 / 15,
                            child: ClipRRect(
                              borderRadius: BorderRadius.circular(18),
                              child: Container(
                                color: AppColors.oxblood.withValues(alpha: 0.94),
                                child: Stack(
                                  fit: StackFit.expand,
                                  children: [
                                    GestureDetector(
                                      onTap: capturing ? null : onOpenCameraStudio,
                                      child: _PortraitCameraPreview(
                                        controller: cameraController!,
                                      ),
                                    ),
                                    IgnorePointer(
                                      child: CustomPaint(
                                        painter: _BodyAlignmentGuidePainter(
                                          isSidePose:
                                              nextPose == ScanPhotoPose.side,
                                        ),
                                      ),
                                    ),
                                    Positioned(
                                      top: 10,
                                      left: 10,
                                      child: Container(
                                        padding: const EdgeInsets.symmetric(
                                          horizontal: 10,
                                          vertical: 5,
                                        ),
                                        decoration: BoxDecoration(
                                          color: Colors.black54,
                                          borderRadius:
                                              BorderRadius.circular(20),
                                        ),
                                        child: Text(
                                          nextPose == ScanPhotoPose.front
                                              ? 'STEP 1 · FRONT'
                                              : nextPose == ScanPhotoPose.side
                                                  ? 'STEP 2 · SIDE'
                                                  : 'BOTH READY',
                                          style: AppTextStyles.label(
                                            fontSize: 11,
                                            color: AppColors.champagne,
                                            fontWeight: FontWeight.w700,
                                          ),
                                        ),
                                      ),
                                    ),
                                    Positioned(
                                      top: 8,
                                      right: 8,
                                      child: Row(
                                        mainAxisSize: MainAxisSize.min,
                                        children: [
                                          Material(
                                            color: AppColors.champagne,
                                            borderRadius:
                                                BorderRadius.circular(20),
                                            child: InkWell(
                                              borderRadius:
                                                  BorderRadius.circular(20),
                                              onTap: capturing
                                                  ? null
                                                  : onOpenCameraStudio,
                                              child: Padding(
                                                padding:
                                                    const EdgeInsets.symmetric(
                                                  horizontal: 10,
                                                  vertical: 7,
                                                ),
                                                child: Row(
                                                  mainAxisSize:
                                                      MainAxisSize.min,
                                                  children: [
                                                    const Icon(
                                                      Icons.fullscreen_rounded,
                                                      size: 16,
                                                      color:
                                                          AppColors.oxbloodDeep,
                                                    ),
                                                    const SizedBox(width: 4),
                                                    Text(
                                                      'Full Screen',
                                                      style:
                                                          AppTextStyles.label(
                                                        fontSize: 11,
                                                        color: AppColors
                                                            .oxbloodDeep,
                                                        fontWeight:
                                                            FontWeight.w700,
                                                      ),
                                                    ),
                                                  ],
                                                ),
                                              ),
                                            ),
                                          ),
                                          const SizedBox(width: 6),
                                          Material(
                                            color: Colors.black54,
                                            shape: const CircleBorder(),
                                            child: IconButton(
                                              key: const Key(
                                                  'switch_camera_button'),
                                              tooltip: 'Switch camera',
                                              onPressed: (canSwitchCamera &&
                                                      !capturing)
                                                  ? onSwitchCamera
                                                  : null,
                                              icon: const Icon(
                                                Icons.cameraswitch_rounded,
                                                color: Colors.white,
                                              ),
                                            ),
                                          ),
                                        ],
                                      ),
                                    ),
                                    Positioned(
                                      bottom: 14,
                                      left: 0,
                                      right: 0,
                                      child: Column(
                                        mainAxisSize: MainAxisSize.min,
                                        children: [
                                          GestureDetector(
                                            key: const Key(
                                                'scan_shutter_button'),
                                            onTap: capturing
                                                ? null
                                                : (nextPose ==
                                                        ScanPhotoPose.side
                                                    ? onCaptureSide
                                                    : onCaptureFront),
                                            child: Container(
                                              width: 68,
                                              height: 68,
                                              padding: const EdgeInsets.all(4),
                                              decoration: BoxDecoration(
                                                shape: BoxShape.circle,
                                                border: Border.all(
                                                  color: AppColors.ivory,
                                                  width: 3,
                                                ),
                                                color: Colors.black26,
                                              ),
                                              child: Container(
                                                decoration: BoxDecoration(
                                                  shape: BoxShape.circle,
                                                  color: capturing
                                                      ? AppColors.muted
                                                      : AppColors.champagne,
                                                ),
                                                child: const Icon(
                                                  Icons.camera_alt_rounded,
                                                  color: AppColors.oxblood,
                                                  size: 28,
                                                ),
                                              ),
                                            ),
                                          ),
                                          const SizedBox(height: 6),
                                          Container(
                                            padding: const EdgeInsets.symmetric(
                                              horizontal: 10,
                                              vertical: 3,
                                            ),
                                            decoration: BoxDecoration(
                                              color: Colors.black54,
                                              borderRadius:
                                                  BorderRadius.circular(12),
                                            ),
                                            child: Text(
                                              nextPose == ScanPhotoPose.front
                                                  ? 'Tap to take Front photo'
                                                  : nextPose ==
                                                          ScanPhotoPose.side
                                                      ? 'Tap to take Side photo'
                                                      : 'Tap to retake Front photo',
                                              style: AppTextStyles.label(
                                                fontSize: 11.5,
                                                color: AppColors.ivory,
                                              ),
                                            ),
                                          ),
                                        ],
                                      ),
                                    ),
                                    if (countdown > 0)
                                      Positioned.fill(
                                        child: ColoredBox(
                                          color: Colors.black
                                              .withValues(alpha: 0.4),
                                          child: Center(
                                            child: Text(
                                              '$countdown',
                                              style: AppTextStyles.heading(
                                                fontSize: 72,
                                                color: AppColors.ivory,
                                              ),
                                            ),
                                          ),
                                        ),
                                      ),
                                  ],
                                ),
                              ),
                            ),
                          ),
                        )
                      : GestureDetector(
                          onTap: capturing ? null : onOpenCameraStudio,
                          child: ClipRRect(
                            borderRadius: BorderRadius.circular(16),
                            child: Container(
                              height: 92,
                              width: double.infinity,
                              color: AppColors.oxblood.withValues(alpha: 0.94),
                              child: Center(
                                child: Padding(
                                  padding: const EdgeInsets.all(10),
                                  child: Column(
                                    mainAxisSize: MainAxisSize.min,
                                    children: [
                                      const Icon(
                                        Icons.accessibility_new_rounded,
                                        size: 30,
                                        color: AppColors.champagne,
                                      ),
                                      const SizedBox(height: 4),
                                      Text(
                                        cameraInitializing
                                            ? 'Starting camera…'
                                            : (cameraNotice ??
                                                'Align your full body inside the frame'),
                                        textAlign: TextAlign.center,
                                        style: AppTextStyles.body(
                                          color: AppColors.ivory,
                                          fontSize: 12,
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                              ),
                            ),
                          ),
                        ),
                ),
                const SizedBox(height: 12),
                Row(
                  children: [
                    Text(
                      'Self-timer',
                      style: AppTextStyles.label(color: AppColors.muted),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: Wrap(
                        spacing: 8,
                        children: [
                          for (final seconds in const [0, 3, 10])
                            ChoiceChip(
                              key: Key('self_timer_${seconds}s'),
                              label: Text(seconds == 0 ? 'Off' : '${seconds}s'),
                              selected: selfTimerSeconds == seconds,
                              onSelected: (_) => onSelfTimerChanged(seconds),
                              materialTapTargetSize:
                                  MaterialTapTargetSize.shrinkWrap,
                              visualDensity: VisualDensity.compact,
                            ),
                        ],
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                if (state.hasFrontPhoto || state.hasSidePhoto) ...[
                  Row(
                    children: [
                      Expanded(
                        child: _CapturedPhotoPreviewTile(
                          label: 'Front',
                          captured: state.hasFrontPhoto,
                          bytes: state.frontPreviewBytes,
                        ),
                      ),
                      const SizedBox(width: 10),
                      Expanded(
                        child: _CapturedPhotoPreviewTile(
                          label: 'Side',
                          captured: state.hasSidePhoto,
                          bytes: state.sidePreviewBytes,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 12),
                ],
                const SizedBox(height: 10),
                Row(
                  children: [
                    Expanded(
                      child: OutlinedButton.icon(
                        key: const Key('capture_front_photo_button'),
                        onPressed: capturing ? null : onCaptureFront,
                        icon: Icon(
                          state.hasFrontPhoto
                              ? Icons.check_circle
                              : Icons.camera_alt_outlined,
                          color: state.hasFrontPhoto
                              ? AppColors.success
                              : AppColors.oxblood,
                          size: 18,
                        ),
                        label: Text(
                          state.hasFrontPhoto
                              ? 'Retake Front'
                              : 'Take Front',
                        ),
                      ),
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: OutlinedButton.icon(
                        key: const Key('capture_side_photo_button'),
                        onPressed: capturing ? null : onCaptureSide,
                        icon: Icon(
                          state.hasSidePhoto
                              ? Icons.check_circle
                              : Icons.camera_alt_outlined,
                          color: state.hasSidePhoto
                              ? AppColors.success
                              : AppColors.oxblood,
                          size: 18,
                        ),
                        label: Text(
                          state.hasSidePhoto ? 'Retake Side' : 'Take Side',
                        ),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 10),
                SizedBox(
                  width: double.infinity,
                  child: ElevatedButton.icon(
                    key: const Key('open_guided_camera_studio_button'),
                    onPressed: capturing ? null : onOpenCameraStudio,
                    style: ElevatedButton.styleFrom(
                      backgroundColor: AppColors.oxblood,
                      foregroundColor: AppColors.champagne,
                      padding: const EdgeInsets.symmetric(vertical: 14),
                      shape: RoundedRectangleBorder(
                        borderRadius: BorderRadius.circular(14),
                      ),
                    ),
                    icon: const Icon(Icons.fullscreen_rounded, size: 22),
                    label: Text(
                      state.hasFrontPhoto && state.hasSidePhoto
                          ? 'Retake in Full-Screen Body Scan Studio'
                          : 'Open Full-Screen Body Scan Studio',
                      style: AppTextStyles.body(
                        fontWeight: FontWeight.w700,
                        color: AppColors.champagne,
                      ),
                    ),
                  ),
                ),
                const SizedBox(height: 10),
                const _HowScanWorksStrip(),
                const SizedBox(height: 10),
                Row(
                  children: [
                    const Icon(
                      Icons.phonelink_erase_outlined,
                      size: 16,
                      color: AppColors.muted,
                    ),
                    const SizedBox(width: 6),
                    Expanded(
                      child: Text(
                        'Photos are deleted from your device right after upload.',
                        style: AppTextStyles.body(
                          fontSize: 12,
                          color: AppColors.muted,
                        ),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
        if (state.error != null) ...[
          const SizedBox(height: 12),
          Container(
            padding: const EdgeInsets.all(12),
            decoration: BoxDecoration(
              color: AppColors.error.withValues(alpha: 0.1),
              borderRadius: BorderRadius.circular(12),
              border: Border.all(color: AppColors.error),
            ),
            child: Text(
              state.error!.message,
              style: AppTextStyles.body(
                color: AppColors.error,
                fontSize: 13,
              ),
            ),
          ),
        ],
        const SizedBox(height: 20),
        if (!quotaExhausted && !state.canSubmitScan) ...[
          Text(
            _missingRequirementHint(state, unit),
            key: const Key('scan_readiness_hint'),
            textAlign: TextAlign.center,
            style: AppTextStyles.body(
              fontSize: 12.5,
              color: AppColors.muted,
            ),
          ),
          const SizedBox(height: 8),
        ],
        ElevatedButton(
          key: const Key('submit_quick_scan_button'),
          onPressed: (!quotaExhausted && state.canSubmitScan) ? onSubmit : null,
          child: const Text('Upload & Estimate Measurements'),
        ),
        ],
      ),
    );
  }

  String _missingRequirementHint(QuickScanState s, MeasurementUnit u) {
    final validHeight =
        s.heightCm != null && s.heightCm! >= 60 && s.heightCm! <= 250;
    if (!validHeight) {
      return u == MeasurementUnit.cm
          ? 'Enter a valid height (60–250 cm) above to enable estimation.'
          : 'Enter a valid height in feet and inches (e.g. 5 ft 8 in) above to enable estimation.';
    }
    if (!s.hasFrontPhoto && !s.hasSidePhoto) {
      return 'Take both your Front and Side photos to continue.';
    }
    if (!s.hasFrontPhoto) {
      return 'Take your Front photo to continue.';
    }
    return 'Take your Side photo to continue.';
  }
}

class _PortraitCameraPreview extends StatelessWidget {
  final CameraController controller;

  const _PortraitCameraPreview({required this.controller});

  @override
  Widget build(BuildContext context) {
    final previewSize = controller.value.previewSize;
    final portraitAspectRatio =
        (previewSize != null && previewSize.width > 0 && previewSize.height > 0)
            ? previewSize.height / previewSize.width
            : (1 / controller.value.aspectRatio);
    final safeRatio = portraitAspectRatio.clamp(0.4, 1.0);

    return ClipRect(
      child: FittedBox(
        fit: BoxFit.cover,
        child: SizedBox(
          width: 300,
          height: 300 / safeRatio,
          child: CameraPreview(controller),
        ),
      ),
    );
  }
}

class _StepPill extends StatelessWidget {
  final String number;
  final String label;
  final bool done;
  final bool active;

  const _StepPill({
    required this.number,
    required this.label,
    required this.done,
    required this.active,
  });

  @override
  Widget build(BuildContext context) {
    final bg = done
        ? AppColors.success.withValues(alpha: 0.14)
        : (active ? AppColors.oxblood : AppColors.ivory);
    final fg = done
        ? AppColors.success
        : (active ? AppColors.champagne : AppColors.muted);

    return Expanded(
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 7),
        decoration: BoxDecoration(
          color: bg,
          borderRadius: BorderRadius.circular(10),
          border: Border.all(
            color: done
                ? AppColors.success
                : (active ? AppColors.oxblood : AppColors.border),
          ),
        ),
        child: Row(
          mainAxisAlignment: MainAxisAlignment.center,
          children: [
            Icon(
              done ? Icons.check_circle : Icons.radio_button_checked,
              size: 15,
              color: fg,
            ),
            const SizedBox(width: 6),
            Flexible(
              child: Text(
                '$number. $label',
                overflow: TextOverflow.ellipsis,
                style: AppTextStyles.label(
                  fontSize: 12,
                  color: fg,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _CapturedPhotoPreviewTile extends StatelessWidget {
  final String label;
  final bool captured;
  final Uint8List? bytes;

  const _CapturedPhotoPreviewTile({
    required this.label,
    required this.captured,
    required this.bytes,
  });

  @override
  Widget build(BuildContext context) {
    final canRenderImage = captured && bytes != null && bytes!.length > 64;
    return Container(
      padding: const EdgeInsets.all(8),
      decoration: BoxDecoration(
        color: AppColors.ivory,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(
          color: captured ? AppColors.success : AppColors.border,
        ),
      ),
      child: Row(
        children: [
          ClipRRect(
            borderRadius: BorderRadius.circular(8),
            child: Container(
              width: 44,
              height: 56,
              color: AppColors.champagne.withValues(alpha: 0.25),
              child: canRenderImage
                  ? Image.memory(
                      bytes!,
                      fit: BoxFit.cover,
                      errorBuilder: (_, __, ___) => const Icon(
                        Icons.check_circle,
                        color: AppColors.success,
                      ),
                    )
                  : Icon(
                      captured
                          ? Icons.check_circle
                          : Icons.person_outline_rounded,
                      color: captured ? AppColors.success : AppColors.muted,
                    ),
            ),
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Column(
              mainAxisSize: MainAxisSize.min,
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  '$label photo',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: AppTextStyles.label(
                    fontSize: 12.5,
                    color: AppColors.ink,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  captured ? 'Captured' : 'Pending',
                  maxLines: 1,
                  overflow: TextOverflow.ellipsis,
                  style: AppTextStyles.body(
                    fontSize: 11.5,
                    color: captured ? AppColors.success : AppColors.muted,
                  ),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _BodyAlignmentGuidePainter extends CustomPainter {
  final bool isSidePose;

  const _BodyAlignmentGuidePainter({required this.isSidePose});

  @override
  void paint(Canvas canvas, Size size) {
    final guidePaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.85)
      ..style = PaintingStyle.stroke
      ..strokeWidth = 2.0;

    final fillPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.12)
      ..style = PaintingStyle.fill;

    final topY = size.height * 0.12;
    final bottomY = size.height * 0.78;
    final bodyH = bottomY - topY;
    final cx = size.width / 2;

    // Top (head) and bottom (feet) horizontal guide lines
    canvas.drawLine(
      Offset(size.width * 0.22, topY),
      Offset(size.width * 0.78, topY),
      guidePaint,
    );
    canvas.drawLine(
      Offset(size.width * 0.22, bottomY),
      Offset(size.width * 0.78, bottomY),
      guidePaint,
    );

    // Head circle
    final headRadius = bodyH * 0.068;
    final headCenter = Offset(cx, topY + headRadius + 2);
    canvas.drawCircle(headCenter, headRadius, fillPaint);
    canvas.drawCircle(headCenter, headRadius, guidePaint);

    // Body silhouette outline (wider shoulders/arms for front, slimmer for side)
    final neckY = headCenter.dy + headRadius + bodyH * 0.025;
    final shoulderY = neckY + bodyH * 0.035;
    final waistY = topY + bodyH * 0.44;
    final hipY = topY + bodyH * 0.54;
    final halfShoulder = isSidePose ? size.width * 0.095 : size.width * 0.18;
    final halfWaist = isSidePose ? size.width * 0.08 : size.width * 0.12;
    final halfHip = isSidePose ? size.width * 0.095 : size.width * 0.145;
    final halfFoot = isSidePose ? size.width * 0.065 : size.width * 0.11;

    final body = Path()
      ..moveTo(cx - halfShoulder, shoulderY)
      ..quadraticBezierTo(cx, neckY - 4, cx + halfShoulder, shoulderY)
      ..lineTo(cx + halfWaist, waistY)
      ..lineTo(cx + halfHip, hipY)
      ..lineTo(cx + halfFoot, bottomY)
      ..lineTo(cx - halfFoot, bottomY)
      ..lineTo(cx - halfHip, hipY)
      ..lineTo(cx - halfWaist, waistY)
      ..close();

    canvas.drawPath(body, fillPaint);
    canvas.drawPath(body, guidePaint);

    // Subtle arms-slightly-out cues for front pose
    if (!isSidePose) {
      final wristY = topY + bodyH * 0.52;
      canvas.drawLine(
        Offset(cx - halfShoulder, shoulderY + 4),
        Offset(cx - halfShoulder - size.width * 0.06, wristY),
        guidePaint,
      );
      canvas.drawLine(
        Offset(cx + halfShoulder, shoulderY + 4),
        Offset(cx + halfShoulder + size.width * 0.06, wristY),
        guidePaint,
      );
    }
  }

  @override
  bool shouldRepaint(covariant _BodyAlignmentGuidePainter oldDelegate) =>
      oldDelegate.isSidePose != isSidePose;
}

class _ScanResultView extends StatelessWidget {
  final ScanResult result;
  final MeasurementUnit unit;
  final VoidCallback onDone;
  final VoidCallback onRetake;
  final VoidCallback onRefineManually;

  const _ScanResultView({
    required this.result,
    required this.unit,
    required this.onDone,
    required this.onRetake,
    required this.onRefineManually,
  });

  @override
  Widget build(BuildContext context) {
    final values = result.measurements?.toMeasurementValues();
    final rows = <(String, double?)>[
      for (final spec in MeasurementFieldSpec.all)
        if (spec.key != 'heightCm') (spec.label, values?.valueFor(spec.key)),
    ].where((r) => r.$2 != null).toList();

    return ListView(
      padding: const EdgeInsets.all(20),
      children: [
        Row(
          children: [
            Expanded(
              child: Text(
                'Quick Scan Estimate Ready',
                style: AppTextStyles.heading(fontSize: 22),
              ),
            ),
            const EstimateBadge(label: 'Estimate Only'),
          ],
        ),
        const SizedBox(height: 12),
        if (result.retakeRecommended) ...[
          ScanRetakeCard(result: result),
          const SizedBox(height: 12),
        ] else if (result.consistencyScore != null) ...[
          ScanConsistencyNote(score: result.consistencyScore!),
          const SizedBox(height: 12),
        ],
        const EstimateDisclaimerBanner(),
        const SizedBox(height: 16),
        if (values != null) ...[
          MeasurementBodyReportCard(
            values: values,
            unit: unit,
          ),
          const SizedBox(height: 16),
        ],
        Card(
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Estimated Measurements',
                  style: AppTextStyles.label(fontSize: 14),
                ),
                const SizedBox(height: 12),
                for (final row in rows)
                  Padding(
                    padding: const EdgeInsets.only(bottom: 10),
                    child: Row(
                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                      children: [
                        Text(row.$1, style: AppTextStyles.body(fontSize: 14)),
                        Text(
                          unit.formatFromCm(row.$2!),
                          style: AppTextStyles.label(
                            fontSize: 15,
                            color: AppColors.oxblood,
                          ),
                        ),
                      ],
                    ),
                  ),
              ],
            ),
          ),
        ),
        const SizedBox(height: 20),
        if (result.retakeRecommended) ...[
          ElevatedButton(
            onPressed: onRetake,
            child: const Text('Retake Scan'),
          ),
          const SizedBox(height: 10),
          OutlinedButton(
            onPressed: onDone,
            child: const Text('Keep This Estimate'),
          ),
        ] else
          ElevatedButton(
            onPressed: onDone,
            child: const Text('View in Current Measurements'),
          ),
        const SizedBox(height: 10),
        OutlinedButton(
          onPressed: onRefineManually,
          child: const Text('Refine Manually'),
        ),
      ],
    );
  }
}

class _HowScanWorksStrip extends StatelessWidget {
  const _HowScanWorksStrip();

  @override
  Widget build(BuildContext context) {
    const items = [
      (Icons.smartphone_rounded, '1. Prop phone', '2–3 m back'),
      (Icons.accessibility_new_rounded, '2. Front & Side', 'Auto timer'),
      (Icons.straighten_rounded, '3. Body Report', 'Instant fit'),
    ];
    return Row(
      children: [
        for (var i = 0; i < items.length; i++) ...[
          if (i > 0) const SizedBox(width: 6),
          Expanded(
            child: Container(
              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 6),
              decoration: BoxDecoration(
                color: AppColors.champagne.withValues(alpha: 0.14),
                borderRadius: BorderRadius.circular(10),
                border: Border.all(
                  color: AppColors.champagne.withValues(alpha: 0.35),
                ),
              ),
              child: Column(
                mainAxisSize: MainAxisSize.min,
                children: [
                  Icon(items[i].$1, size: 16, color: AppColors.oxblood),
                  const SizedBox(height: 2),
                  Text(
                    items[i].$2,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    textAlign: TextAlign.center,
                    style: AppTextStyles.label(
                      fontSize: 10.5,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                  Text(
                    items[i].$3,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    textAlign: TextAlign.center,
                    style: AppTextStyles.body(
                      fontSize: 10,
                      color: AppColors.muted,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ],
    );
  }
}
