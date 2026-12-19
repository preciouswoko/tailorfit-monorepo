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
import '../widgets/scan_consistency_widgets.dart';
import '../widgets/unit_toggle.dart';

class QuickScanPage extends ConsumerStatefulWidget {
  final MeasurementSetSummary? initialTargetSet;

  const QuickScanPage({super.key, this.initialTargetSet});

  @override
  ConsumerState<QuickScanPage> createState() => _QuickScanPageState();
}

class _QuickScanPageState extends ConsumerState<QuickScanPage> {
  final _heightController = TextEditingController();
  final _weightController = TextEditingController();
  final _newProfileNameController = TextEditingController();

  bool _creatingNewProfile = false;
  String? _selectedTargetSetId;
  MeasurementRelationship _newProfileRelationship =
      MeasurementRelationship.spouse;
  bool _initialTargetApplied = false;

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

  void _syncTargetProfile() {
    final notifier = ref.read(quickScanControllerProvider.notifier);
    if (_creatingNewProfile) {
      final rawName = _newProfileNameController.text.trim();
      notifier.setTargetProfile(
        name: rawName.isEmpty ? _newProfileRelationship.defaultName : rawName,
        relationship: _newProfileRelationship,
      );
    } else {
      notifier.setTargetProfile(setId: _selectedTargetSetId);
    }
  }

  @override
  void dispose() {
    _heightController.dispose();
    _weightController.dispose();
    _newProfileNameController.dispose();
    _cameraController?.dispose();
    super.dispose();
  }

  void _syncBodyMetrics(MeasurementUnit unit) {
    final rawHeight = _heightController.text.trim();
    final parsedHeight = double.tryParse(rawHeight);
    final heightCm = parsedHeight != null && parsedHeight > 0
        ? unit.toCm(parsedHeight)
        : null;

    final rawWeight = _weightController.text.trim();
    final parsedWeight = double.tryParse(rawWeight);
    final weightKg =
        parsedWeight != null && parsedWeight > 0 ? parsedWeight : null;

    ref.read(quickScanControllerProvider.notifier).setBodyMetrics(
          heightCm: heightCm,
          weightKg: weightKg,
        );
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
                onChanged: (next) {
                  final raw = _heightController.text.trim();
                  final parsed = double.tryParse(raw);
                  if (parsed != null && parsed > 0) {
                    final cm = unit.toCm(parsed);
                    _heightController.text = next.formatForInput(cm);
                  }
                  ref.read(measurementUnitProvider.notifier).state = next;
                  _syncBodyMetrics(next);
                },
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
              setState(() => _newProfileRelationship = rel);
              _syncTargetProfile();
            },
            onNewProfileNameChanged: _syncTargetProfile,
            premiumAvailable: premiumAvailable,
            onUpgrade: premiumAvailable ? _openPremiumFromLimit : null,
            onEnterManually: _openManualEntryFromLimit,
            heightController: _heightController,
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
  final VoidCallback onNewProfileNameChanged;
  final VoidCallback? onUpgrade;
  final VoidCallback onEnterManually;
  final TextEditingController heightController;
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
    required this.onNewProfileNameChanged,
    required this.premiumAvailable,
    required this.onUpgrade,
    required this.onEnterManually,
    required this.heightController,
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
    required this.onSubmit,
  });

  @override
  Widget build(BuildContext context) {
    final nextPose = !state.hasFrontPhoto
        ? ScanPhotoPose.front
        : (!state.hasSidePhoto ? ScanPhotoPose.side : null);
    final quotaExhausted = quota?.isExhausted ?? false;

    return ListView(
      padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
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
                  const SizedBox(height: 10),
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
                  '1. Height (60–250 cm)',
                  style: AppTextStyles.heading(fontSize: 18),
                ),
                const SizedBox(height: 10),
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
                        decoration: InputDecoration(
                          labelText: 'Height (${unit.symbol})',
                          hintText: unit == MeasurementUnit.cm ? '175' : '69',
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
                          labelText: 'Weight (kg, optional)',
                          hintText: '70',
                        ),
                      ),
                    ),
                  ],
                ),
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
                const SizedBox(height: 6),
                Text(
                  nextPose == ScanPhotoPose.front
                      ? 'Stand 2 metres back in good lighting, facing the camera with arms relaxed slightly away from your sides.'
                      : nextPose == ScanPhotoPose.side
                          ? 'Turn 90° sideways, stand tall with heels together, and keep your full body in frame.'
                          : 'Both photos captured. They will be uploaded securely and deleted from your phone immediately.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
                const SizedBox(height: 12),
                ClipRRect(
                  borderRadius: BorderRadius.circular(14),
                  child: Container(
                    height: 200,
                    width: double.infinity,
                    color: AppColors.oxblood.withValues(alpha: 0.92),
                    child: cameraController != null &&
                            cameraController!.value.isInitialized
                        ? Stack(
                            fit: StackFit.expand,
                            children: [
                              CameraPreview(cameraController!),
                              Center(
                                child: Container(
                                  width: 120,
                                  height: 170,
                                  decoration: BoxDecoration(
                                    borderRadius: BorderRadius.circular(16),
                                    border: Border.all(
                                      color: AppColors.champagne,
                                      width: 2,
                                    ),
                                  ),
                                ),
                              ),
                              Positioned(
                                top: 8,
                                right: 8,
                                child: Material(
                                  color: Colors.black54,
                                  shape: const CircleBorder(),
                                  child: IconButton(
                                    key: const Key('switch_camera_button'),
                                    tooltip: 'Switch camera',
                                    onPressed: (canSwitchCamera && !capturing)
                                        ? onSwitchCamera
                                        : null,
                                    icon: const Icon(
                                      Icons.cameraswitch_rounded,
                                      color: Colors.white,
                                    ),
                                  ),
                                ),
                              ),
                              if (countdown > 0)
                                Positioned.fill(
                                  child: ColoredBox(
                                    color: Colors.black.withValues(alpha: 0.35),
                                    child: Center(
                                      child: Text(
                                        '$countdown',
                                        style: AppTextStyles.heading(
                                          fontSize: 64,
                                          color: AppColors.ivory,
                                        ),
                                      ),
                                    ),
                                  ),
                                ),
                            ],
                          )
                        : Center(
                            child: Padding(
                              padding: const EdgeInsets.all(16),
                              child: Column(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  const Icon(
                                    Icons.accessibility_new_rounded,
                                    size: 46,
                                    color: AppColors.champagne,
                                  ),
                                  const SizedBox(height: 8),
                                  Text(
                                    cameraInitializing
                                        ? 'Starting camera…'
                                        : (cameraNotice ??
                                            'Align your full body inside the frame'),
                                    textAlign: TextAlign.center,
                                    style: AppTextStyles.body(
                                      color: AppColors.ivory,
                                      fontSize: 13,
                                    ),
                                  ),
                                ],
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
                const SizedBox(height: 14),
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
                          state.hasFrontPhoto ? 'Retake Front' : 'Front Photo',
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
                          state.hasSidePhoto ? 'Retake Side' : 'Side Photo',
                        ),
                      ),
                    ),
                  ],
                ),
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
        ElevatedButton(
          key: const Key('submit_quick_scan_button'),
          onPressed: (!quotaExhausted && state.canSubmitScan) ? onSubmit : null,
          child: const Text('Upload & Estimate Measurements'),
        ),
      ],
    );
  }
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
          ScanRetakeCard(result: result, onRetake: onRetake),
          const SizedBox(height: 12),
        ] else if (result.consistencyScore != null) ...[
          ScanConsistencyNote(score: result.consistencyScore!),
          const SizedBox(height: 12),
        ],
        const EstimateDisclaimerBanner(),
        const SizedBox(height: 16),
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
