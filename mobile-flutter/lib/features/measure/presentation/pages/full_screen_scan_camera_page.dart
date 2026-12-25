import 'dart:async';
import 'dart:io';

import 'package:camera/camera.dart';
import 'package:flutter/material.dart';
import 'package:flutter/services.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/services/scan_photo_capture_service.dart';

/// Result returned by [FullScreenScanCameraPage] containing captured Front and
/// Side ephemeral scan photos (never saved to gallery per NDPA).
class GuidedCameraStudioResult {
  final CapturedScanPhoto? frontPhoto;
  final CapturedScanPhoto? sidePhoto;

  const GuidedCameraStudioResult({this.frontPhoto, this.sidePhoto});
}

/// Full-screen edge-to-edge body-scan studio with hands-free Front -> Side
/// self-timer capture, anatomical alignment mesh guide, flash & camera flip,
/// and instant photo review.
class FullScreenScanCameraPage extends StatefulWidget {
  final ScanPhotoPose initialPose;
  final bool hasFrontAlready;
  final bool hasSideAlready;
  final bool isSeatedMode;

  const FullScreenScanCameraPage({
    super.key,
    this.initialPose = ScanPhotoPose.front,
    this.hasFrontAlready = false,
    this.hasSideAlready = false,
    this.isSeatedMode = false,
  });

  @override
  State<FullScreenScanCameraPage> createState() =>
      _FullScreenScanCameraPageState();
}

class _FullScreenScanCameraPageState extends State<FullScreenScanCameraPage> {
  CameraController? _controller;
  List<CameraDescription> _cameras = const [];
  CameraDescription? _activeCamera;
  bool _initializing = true;
  String? _error;

  late ScanPhotoPose _pose;
  FlashMode _flashMode = FlashMode.off;
  int _timerSeconds = 5;
  int _countdown = 0;
  String? _countdownCue;
  bool _capturing = false;
  bool _handsFreeAutoSequence = true;
  bool _flashShutterEffect = false;

  CapturedScanPhoto? _pendingReview;
  Uint8List? _pendingReviewBytes;
  CapturedScanPhoto? _acceptedFront;
  CapturedScanPhoto? _acceptedSide;
  bool _returnedResult = false;

  @override
  void initState() {
    super.initState();
    _pose = widget.initialPose;
    unawaited(_initCameras());
  }

  Future<void> _initCameras() async {
    try {
      final cameras = await availableCameras();
      if (!mounted) return;
      _cameras = cameras;
      if (cameras.isEmpty) {
        setState(() {
          _initializing = false;
          _error = 'No camera detected on this device.';
        });
        return;
      }
      // Default to front camera so solo users can prop their phone and see
      // themselves align inside the guide (one-tap switch to rear available).
      final preferred = cameras.firstWhere(
        (c) => c.lensDirection == CameraLensDirection.front,
        orElse: () => cameras.first,
      );
      await _startController(preferred);
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _initializing = false;
        _error = 'Camera permission is required to capture body scan photos.';
      });
    }
  }

  Future<void> _startController(CameraDescription cam) async {
    final prev = _controller;
    _controller = null;
    if (mounted) setState(() => _initializing = true);
    await prev?.dispose();

    final next = CameraController(
      cam,
      ResolutionPreset.high,
      enableAudio: false,
      imageFormatGroup: ImageFormatGroup.jpeg,
    );
    try {
      await next.initialize();
      try {
        await next.setFlashMode(_flashMode);
      } catch (_) {}
      if (!mounted) {
        await next.dispose();
        return;
      }
      setState(() {
        _activeCamera = cam;
        _controller = next;
        _initializing = false;
        _error = null;
      });
    } catch (_) {
      await next.dispose();
      if (!mounted) return;
      setState(() {
        _initializing = false;
        _error = 'Could not start the camera right now.';
      });
    }
  }

  Future<void> _flipCamera() async {
    if (_cameras.length < 2 || _capturing || _initializing) return;
    final next = _cameras.firstWhere(
      (c) => c.lensDirection != _activeCamera?.lensDirection,
      orElse: () => _cameras.first,
    );
    await _startController(next);
  }

  Future<void> _cycleFlash() async {
    final ctrl = _controller;
    if (ctrl == null || !ctrl.value.isInitialized) return;
    final next = switch (_flashMode) {
      FlashMode.off => FlashMode.auto,
      FlashMode.auto => FlashMode.torch,
      _ => FlashMode.off,
    };
    try {
      await ctrl.setFlashMode(next);
      if (mounted) setState(() => _flashMode = next);
    } catch (_) {
      if (mounted) setState(() => _flashMode = FlashMode.off);
    }
  }

  Future<void> _runCountdown(int seconds, String cue) async {
    if (seconds <= 0) return;
    for (var rem = seconds; rem > 0; rem--) {
      if (!mounted) return;
      setState(() {
        _countdown = rem;
        _countdownCue = cue;
      });
      unawaited(HapticFeedback.selectionClick());
      await Future<void>.delayed(const Duration(seconds: 1));
    }
    if (!mounted) return;
    setState(() {
      _countdown = 0;
      _countdownCue = null;
    });
  }

  Future<(CapturedScanPhoto, Uint8List)?> _takeSinglePhoto(
      ScanPhotoPose pose) async {
    final ctrl = _controller;
    if (ctrl == null || !ctrl.value.isInitialized) return null;
    unawaited(HapticFeedback.heavyImpact());
    if (mounted) {
      setState(() => _flashShutterEffect = true);
      Future<void>.delayed(const Duration(milliseconds: 140), () {
        if (mounted) setState(() => _flashShutterEffect = false);
      });
    }
    final xfile = await ctrl.takePicture();
    final bytes = await File(xfile.path).readAsBytes();
    final photo = CapturedScanPhoto(
      pose: pose,
      tempFilePath: xfile.path,
      bytes: bytes,
    );
    return (photo, bytes);
  }

  Future<void> _snap() async {
    final ctrl = _controller;
    if (_capturing || ctrl == null || !ctrl.value.isInitialized) return;
    setState(() => _capturing = true);

    try {
      final shouldAutoAdvanceToSide = _handsFreeAutoSequence &&
          _timerSeconds > 0 &&
          _pose == ScanPhotoPose.front &&
          !widget.hasSideAlready &&
          _acceptedSide == null;

      await _runCountdown(
        _timerSeconds,
        widget.isSeatedMode
            ? (_pose == ScanPhotoPose.front
                ? 'Sit upright facing camera · Fit head, shoulders & hips inside guide'
                : 'Turn 90° sideways in your seat · Keep back straight')
            : (_pose == ScanPhotoPose.front
                ? 'Step back · Face the camera · Arms slightly away · Feet hip-width apart'
                : 'Turn 90° sideways · Stand tall · Heels together'),
      );
      if (!mounted) return;

      final taken = await _takeSinglePhoto(_pose);
      if (taken == null) {
        setState(() => _capturing = false);
        return;
      }
      final (captured, capturedBytes) = taken;
      if (!mounted) {
        await captured.deleteFromDevice();
        return;
      }

      if (shouldAutoAdvanceToSide) {
        final replaced = _acceptedFront;
        _acceptedFront = captured;
        await replaced?.deleteFromDevice();
        if (!mounted) return;
        setState(() {
          _pose = ScanPhotoPose.side;
        });

        // Give the user time to turn 90 degrees without walking back to phone
        final sideWait = _timerSeconds < 5 ? 5 : _timerSeconds;
        await _runCountdown(
          sideWait,
          'Front captured! Now turn 90° sideways',
        );
        if (!mounted) return;

        final sideTaken = await _takeSinglePhoto(ScanPhotoPose.side);
        if (!mounted) {
          await sideTaken?.$1.deleteFromDevice();
          return;
        }
        if (sideTaken != null) {
          final (sideCaptured, sideBytes) = sideTaken;
          setState(() {
            _pendingReview = sideCaptured;
            _pendingReviewBytes = sideBytes;
            _capturing = false;
          });
          return;
        }
      }

      setState(() {
        _pendingReview = captured;
        _pendingReviewBytes = capturedBytes;
        _capturing = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _capturing = false;
        _countdown = 0;
        _countdownCue = null;
      });
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Could not capture photo. Try again.')),
      );
    }
  }

  Future<void> _retakePending() async {
    await _pendingReview?.deleteFromDevice();
    if (!mounted) return;
    setState(() {
      _pendingReview = null;
      _pendingReviewBytes = null;
    });
  }

  Future<void> _acceptPending() async {
    final photo = _pendingReview;
    if (photo == null) return;

    // Clear pending reference immediately so dispose() never deletes the accepted photo.
    _pendingReview = null;
    _pendingReviewBytes = null;

    if (photo.pose == ScanPhotoPose.front) {
      final replaced = _acceptedFront;
      _acceptedFront = photo;
      await replaced?.deleteFromDevice();
    } else {
      final replaced = _acceptedSide;
      _acceptedSide = photo;
      await replaced?.deleteFromDevice();
    }

    final hasFront = _acceptedFront != null || widget.hasFrontAlready;
    final hasSide = _acceptedSide != null || widget.hasSideAlready;

    if (hasFront && !hasSide && photo.pose == ScanPhotoPose.front) {
      if (!mounted) return;
      setState(() {
        _pose = ScanPhotoPose.side;
      });
      return;
    }

    if (!mounted) return;
    _returnedResult = true;
    Navigator.of(context).pop(
      GuidedCameraStudioResult(
        frontPhoto: _acceptedFront,
        sidePhoto: _acceptedSide,
      ),
    );
  }

  Future<void> _closeStudio() async {
    final pending = _pendingReview;
    _pendingReview = null;
    _pendingReviewBytes = null;
    await pending?.deleteFromDevice();
    if (!mounted) return;
    if (_acceptedFront != null || _acceptedSide != null) {
      _returnedResult = true;
      Navigator.of(context).pop(
        GuidedCameraStudioResult(
          frontPhoto: _acceptedFront,
          sidePhoto: _acceptedSide,
        ),
      );
    } else {
      Navigator.of(context).pop();
    }
  }

  @override
  void dispose() {
    final pending = _pendingReview;
    if (pending != null &&
        !identical(pending, _acceptedFront) &&
        !identical(pending, _acceptedSide)) {
      unawaited(pending.deleteFromDevice());
    }
    if (!_returnedResult) {
      unawaited(_acceptedFront?.deleteFromDevice());
      unawaited(_acceptedSide?.deleteFromDevice());
    }
    _controller?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final ctrl = _controller;
    final isSide = _pose == ScanPhotoPose.side;
    final padding = MediaQuery.paddingOf(context);
    final isFrontCamera =
        _activeCamera?.lensDirection == CameraLensDirection.front;

    return Scaffold(
      backgroundColor: Colors.black,
      body: Stack(
        fit: StackFit.expand,
        children: [
          // Edge-to-edge full-screen camera preview or pending photo review
          if (_pendingReviewBytes != null)
            Positioned.fill(
              child: ColoredBox(
                color: Colors.black,
                child: Image.memory(
                  _pendingReviewBytes!,
                  fit: BoxFit.contain,
                ),
              ),
            )
          else if (ctrl != null && ctrl.value.isInitialized)
            Positioned.fill(child: _StudioCameraPreview(controller: ctrl))
          else
            Center(
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    const Icon(
                      Icons.camera_enhance_outlined,
                      color: AppColors.champagne,
                      size: 56,
                    ),
                    const SizedBox(height: 14),
                    Text(
                      _initializing
                          ? 'Opening Full-Screen Body Scan Camera…'
                          : (_error ?? 'Camera unavailable'),
                      textAlign: TextAlign.center,
                      style: AppTextStyles.body(color: AppColors.ivory),
                    ),
                  ],
                ),
              ),
            ),

          // Full-screen anatomical silhouette & polygonal alignment mesh guide
          if (_pendingReviewBytes == null &&
              ctrl != null &&
              ctrl.value.isInitialized)
            Positioned.fill(
              child: IgnorePointer(
                child: CustomPaint(
                  painter: _AnatomicalSilhouettePainter(
                    isSidePose: isSide,
                    isSeatedMode: widget.isSeatedMode,
                    topInset: padding.top + 104,
                    bottomInset: padding.bottom + 172,
                  ),
                ),
              ),
            ),

          // Brief shutter flash feedback
          if (_flashShutterEffect)
            Positioned.fill(
              child: IgnorePointer(
                child: ColoredBox(
                  color: Colors.white.withValues(alpha: 0.42),
                ),
              ),
            ),

          // Top Studio HUD Bar
          Positioned(
            top: padding.top + 8,
            left: 12,
            right: 12,
            child: Column(
              mainAxisSize: MainAxisSize.min,
              children: [
                Row(
                  children: [
                    _GlassCircleButton(
                      icon: Icons.close_rounded,
                      tooltip: 'Close camera',
                      onPressed: _closeStudio,
                    ),
                    const Spacer(),
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 14,
                        vertical: 7,
                      ),
                      decoration: BoxDecoration(
                        color: Colors.black.withValues(alpha: 0.65),
                        borderRadius: BorderRadius.circular(99),
                        border: Border.all(
                          color: AppColors.champagne.withValues(alpha: 0.65),
                        ),
                      ),
                      child: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Icon(
                            isSide
                                ? Icons.rotate_90_degrees_cw_rounded
                                : Icons.accessibility_new_rounded,
                            size: 14,
                            color: AppColors.champagne,
                          ),
                          const SizedBox(width: 6),
                          Text(
                            isSide
                                ? 'STEP 2 OF 2 · SIDE POSE'
                                : 'STEP 1 OF 2 · FRONT POSE',
                            style: AppTextStyles.label(
                              fontSize: 11.5,
                              color: AppColors.champagne,
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                        ],
                      ),
                    ),
                    const Spacer(),
                    if (_pendingReviewBytes == null) ...[
                      if (!isFrontCamera) ...[
                        _GlassCircleButton(
                          icon: switch (_flashMode) {
                            FlashMode.auto => Icons.flash_auto_rounded,
                            FlashMode.torch => Icons.flash_on_rounded,
                            _ => Icons.flash_off_rounded,
                          },
                          tooltip: 'Toggle flash',
                          onPressed: _cycleFlash,
                        ),
                        const SizedBox(width: 6),
                      ],
                      _GlassCircleButton(
                        icon: Icons.cameraswitch_rounded,
                        tooltip: 'Switch front/rear camera',
                        onPressed: _cameras.length > 1 ? _flipCamera : null,
                      ),
                    ] else
                      const SizedBox(width: 44),
                  ],
                ),
                if (_pendingReviewBytes == null) ...[
                  const SizedBox(height: 8),
                  Container(
                    padding: const EdgeInsets.symmetric(
                      horizontal: 14,
                      vertical: 8,
                    ),
                    decoration: BoxDecoration(
                      color: Colors.black.withValues(alpha: 0.56),
                      borderRadius: BorderRadius.circular(14),
                      border: Border.all(color: Colors.white12),
                    ),
                      child: Text(
                        widget.isSeatedMode
                            ? (isSide
                                ? 'Seated / Adaptive · Turn 90° sideways · Fit HEAD to SEAT inside the gold rails.'
                                : 'Seated / Adaptive · Sit upright facing camera · Fit HEAD, shoulders & hips inside the rails.')
                            : (isSide
                                ? 'Turn 90° sideways · Heels together · Fit HEAD to FEET inside the gold rails.'
                                : 'Prop phone upright 2–3 m away · Face camera · Arms slightly away · Feet hip-width apart.'),
                        textAlign: TextAlign.center,
                      style: AppTextStyles.body(
                        fontSize: 12,
                        color: AppColors.ivory,
                      ),
                    ),
                  ),
                ],
              ],
            ),
          ),

          // Full-screen countdown overlay for hands-free capture
          if (_countdown > 0)
            Positioned.fill(
              child: ColoredBox(
                color: Colors.black.withValues(alpha: 0.45),
                child: Center(
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Container(
                        width: 148,
                        height: 148,
                        decoration: BoxDecoration(
                          shape: BoxShape.circle,
                          color: Colors.black.withValues(alpha: 0.55),
                          border: Border.all(
                            color: AppColors.champagne,
                            width: 4,
                          ),
                        ),
                        alignment: Alignment.center,
                        child: Text(
                          '$_countdown',
                          style: AppTextStyles.display(
                            fontSize: 80,
                            color: AppColors.champagne,
                          ),
                        ),
                      ),
                      if (_countdownCue != null) ...[
                        const SizedBox(height: 18),
                        Container(
                          margin: const EdgeInsets.symmetric(horizontal: 28),
                          padding: const EdgeInsets.symmetric(
                            horizontal: 16,
                            vertical: 10,
                          ),
                          decoration: BoxDecoration(
                            color: Colors.black.withValues(alpha: 0.72),
                            borderRadius: BorderRadius.circular(14),
                          ),
                          child: Text(
                            _countdownCue!,
                            textAlign: TextAlign.center,
                            style: AppTextStyles.body(
                              fontSize: 14.5,
                              color: AppColors.ivory,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                      ],
                    ],
                  ),
                ),
              ),
            ),

          // Bottom Studio Controls or Photo Review Bar
          Positioned(
            left: 0,
            right: 0,
            bottom: 0,
            child: Container(
              padding: EdgeInsets.fromLTRB(
                18,
                16,
                18,
                padding.bottom + 18,
              ),
              decoration: BoxDecoration(
                gradient: LinearGradient(
                  begin: Alignment.topCenter,
                  end: Alignment.bottomCenter,
                  colors: [
                    Colors.transparent,
                    Colors.black.withValues(alpha: 0.88),
                    Colors.black.withValues(alpha: 0.96),
                  ],
                ),
              ),
              child: _pendingReviewBytes != null
                  ? Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        Text(
                          _pose == ScanPhotoPose.side && _acceptedFront != null
                              ? 'Both Front & Side photos ready! Is your full body head-to-feet visible?'
                              : 'Is your full body from head to feet clearly visible?',
                          textAlign: TextAlign.center,
                          style: AppTextStyles.body(
                            fontSize: 13.5,
                            color: AppColors.ivory,
                            fontWeight: FontWeight.w500,
                          ),
                        ),
                        const SizedBox(height: 14),
                        Row(
                          children: [
                            Expanded(
                              child: OutlinedButton(
                                onPressed: _retakePending,
                                style: OutlinedButton.styleFrom(
                                  foregroundColor: AppColors.ivory,
                                  side: const BorderSide(
                                    color: AppColors.champagne,
                                  ),
                                  padding: const EdgeInsets.symmetric(
                                    vertical: 14,
                                  ),
                                  shape: RoundedRectangleBorder(
                                    borderRadius: BorderRadius.circular(14),
                                  ),
                                ),
                                child: const Text('Retake'),
                              ),
                            ),
                            const SizedBox(width: 12),
                            Expanded(
                              child: ElevatedButton(
                                onPressed: _acceptPending,
                                style: ElevatedButton.styleFrom(
                                  backgroundColor: AppColors.champagne,
                                  foregroundColor: AppColors.oxbloodDeep,
                                  padding: const EdgeInsets.symmetric(
                                    vertical: 14,
                                  ),
                                  shape: RoundedRectangleBorder(
                                    borderRadius: BorderRadius.circular(14),
                                  ),
                                ),
                                child: Text(
                                  _pose == ScanPhotoPose.front &&
                                          !widget.hasSideAlready &&
                                          _acceptedSide == null
                                      ? 'Use & Next: Side'
                                      : 'Use Photos',
                                  style: AppTextStyles.body(
                                    fontWeight: FontWeight.w700,
                                    color: AppColors.oxbloodDeep,
                                  ),
                                ),
                              ),
                            ),
                          ],
                        ),
                      ],
                    )
                  : Column(
                      mainAxisSize: MainAxisSize.min,
                      children: [
                        // Timer + Hands-Free Auto Front -> Side toggle
                        Wrap(
                          alignment: WrapAlignment.center,
                          crossAxisAlignment: WrapCrossAlignment.center,
                          spacing: 6,
                          runSpacing: 6,
                          children: [
                            const Icon(
                              Icons.timer_outlined,
                              size: 16,
                              color: AppColors.champagne,
                            ),
                            for (final sec in const [0, 3, 5, 10])
                              GestureDetector(
                                onTap: _capturing
                                    ? null
                                    : () => setState(() => _timerSeconds = sec),
                                child: Container(
                                  padding: const EdgeInsets.symmetric(
                                    horizontal: 11,
                                    vertical: 5,
                                  ),
                                  decoration: BoxDecoration(
                                    color: _timerSeconds == sec
                                        ? AppColors.champagne
                                        : Colors.white12,
                                    borderRadius: BorderRadius.circular(99),
                                  ),
                                  child: Text(
                                    sec == 0 ? 'Off' : '${sec}s',
                                    style: AppTextStyles.label(
                                      fontSize: 11.5,
                                      color: _timerSeconds == sec
                                          ? AppColors.oxbloodDeep
                                          : AppColors.ivory,
                                      fontWeight: FontWeight.w700,
                                    ),
                                  ),
                                ),
                              ),
                            if (_timerSeconds > 0 &&
                                _pose == ScanPhotoPose.front &&
                                !widget.hasSideAlready)
                              GestureDetector(
                                onTap: _capturing
                                    ? null
                                    : () => setState(
                                          () => _handsFreeAutoSequence =
                                              !_handsFreeAutoSequence,
                                        ),
                                child: Container(
                                  padding: const EdgeInsets.symmetric(
                                    horizontal: 10,
                                    vertical: 5,
                                  ),
                                  decoration: BoxDecoration(
                                    color: _handsFreeAutoSequence
                                        ? AppColors.success
                                            .withValues(alpha: 0.25)
                                        : Colors.white12,
                                    borderRadius: BorderRadius.circular(99),
                                    border: Border.all(
                                      color: _handsFreeAutoSequence
                                          ? AppColors.success
                                          : Colors.white24,
                                    ),
                                  ),
                                  child: Row(
                                    mainAxisSize: MainAxisSize.min,
                                    children: [
                                      Icon(
                                        _handsFreeAutoSequence
                                            ? Icons.auto_awesome_rounded
                                            : Icons.touch_app_outlined,
                                        size: 13,
                                        color: AppColors.ivory,
                                      ),
                                      const SizedBox(width: 4),
                                      Text(
                                        _handsFreeAutoSequence
                                            ? 'Auto Front+Side'
                                            : 'Single Shot',
                                        style: AppTextStyles.label(
                                          fontSize: 11,
                                          color: AppColors.ivory,
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                              ),
                          ],
                        ),
                        const SizedBox(height: 14),
                        Row(
                          mainAxisAlignment: MainAxisAlignment.spaceEvenly,
                          children: [
                            _StudioPoseToggle(
                              label: 'Front',
                              selected: !isSide,
                              done: _acceptedFront != null ||
                                  widget.hasFrontAlready,
                              onTap: _capturing
                                  ? null
                                  : () => setState(
                                        () => _pose = ScanPhotoPose.front,
                                      ),
                            ),
                            GestureDetector(
                              key: const Key('studio_shutter_button'),
                              onTap: _capturing ? null : _snap,
                              child: Container(
                                width: 82,
                                height: 82,
                                padding: const EdgeInsets.all(5),
                                decoration: BoxDecoration(
                                  shape: BoxShape.circle,
                                  border: Border.all(
                                    color: AppColors.ivory,
                                    width: 3.5,
                                  ),
                                ),
                                child: Container(
                                  decoration: BoxDecoration(
                                    shape: BoxShape.circle,
                                    color: _capturing
                                        ? AppColors.muted
                                        : AppColors.champagne,
                                  ),
                                  child: const Icon(
                                    Icons.camera_alt_rounded,
                                    color: AppColors.oxbloodDeep,
                                    size: 32,
                                  ),
                                ),
                              ),
                            ),
                            _StudioPoseToggle(
                              label: 'Side',
                              selected: isSide,
                              done: _acceptedSide != null ||
                                  widget.hasSideAlready,
                              onTap: _capturing
                                  ? null
                                  : () => setState(
                                        () => _pose = ScanPhotoPose.side,
                                      ),
                            ),
                          ],
                        ),
                      ],
                    ),
            ),
          ),
        ],
      ),
    );
  }
}

class _StudioCameraPreview extends StatelessWidget {
  final CameraController controller;

  const _StudioCameraPreview({required this.controller});

  @override
  Widget build(BuildContext context) {
    final previewSize = controller.value.previewSize;
    final portraitRatio = (previewSize != null &&
            previewSize.width > 0 &&
            previewSize.height > 0)
        ? previewSize.height / previewSize.width
        : (1 / controller.value.aspectRatio);
    final safeRatio = portraitRatio.clamp(0.4, 1.0);

    return ClipRect(
      child: FittedBox(
        fit: BoxFit.cover,
        child: SizedBox(
          width: 400,
          height: 400 / safeRatio,
          child: CameraPreview(controller),
        ),
      ),
    );
  }
}

class _GlassCircleButton extends StatelessWidget {
  final IconData icon;
  final String tooltip;
  final VoidCallback? onPressed;

  const _GlassCircleButton({
    required this.icon,
    required this.tooltip,
    this.onPressed,
  });

  @override
  Widget build(BuildContext context) {
    return Material(
      color: Colors.black.withValues(alpha: 0.55),
      shape: const CircleBorder(),
      child: IconButton(
        tooltip: tooltip,
        onPressed: onPressed,
        icon: Icon(icon, color: AppColors.ivory, size: 22),
      ),
    );
  }
}

class _StudioPoseToggle extends StatelessWidget {
  final String label;
  final bool selected;
  final bool done;
  final VoidCallback? onTap;

  const _StudioPoseToggle({
    required this.label,
    required this.selected,
    required this.done,
    this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: onTap,
      child: Container(
        width: 82,
        padding: const EdgeInsets.symmetric(vertical: 8),
        decoration: BoxDecoration(
          color: selected
              ? AppColors.champagne.withValues(alpha: 0.24)
              : Colors.white10,
          borderRadius: BorderRadius.circular(12),
          border: Border.all(
            color: selected ? AppColors.champagne : Colors.white24,
          ),
        ),
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Icon(
              done ? Icons.check_circle : Icons.accessibility_new_rounded,
              color: done ? AppColors.success : AppColors.champagne,
              size: 18,
            ),
            const SizedBox(height: 2),
            Text(
              label,
              style: AppTextStyles.label(
                fontSize: 11.5,
                color: AppColors.ivory,
              ),
            ),
          ],
        ),
      ),
    );
  }
}

/// MTailor-inspired full-screen anatomical body alignment overlay with subtle
/// studio vignette, HEAD/FEET gold rails, vertical plumb axis, and polygonal
/// reference contour for Front and Side poses.
class _AnatomicalSilhouettePainter extends CustomPainter {
  final bool isSidePose;
  final bool isSeatedMode;
  final double topInset;
  final double bottomInset;

  const _AnatomicalSilhouettePainter({
    required this.isSidePose,
    required this.isSeatedMode,
    required this.topInset,
    required this.bottomInset,
  });

  @override
  void paint(Canvas canvas, Size size) {
    final topY = topInset.clamp(size.height * 0.14, size.height * 0.24);
    final bottomY =
        (size.height - bottomInset).clamp(size.height * 0.72, size.height * 0.84);
    final h = (bottomY - topY).clamp(160.0, size.height * 0.75);
    final cx = size.width / 2;

    final leftX = size.width * 0.10;
    final rightX = size.width * 0.90;

    // Subtle dark vignette outside the framing rectangle
    final outer = Path()..addRect(Offset.zero & size);
    final inner = Path()
      ..addRRect(
        RRect.fromRectAndRadius(
          Rect.fromLTRB(leftX, topY, rightX, bottomY),
          const Radius.circular(18),
        ),
      );
    final mask = Path.combine(PathOperation.difference, outer, inner);
    canvas.drawPath(
      mask,
      Paint()..color = Colors.black.withValues(alpha: 0.28),
    );

    final railPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.92)
      ..strokeWidth = 2.2
      ..style = PaintingStyle.stroke;

    final contourPaint = Paint()
      ..color = AppColors.ivory.withValues(alpha: 0.88)
      ..strokeWidth = 2.0
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round;

    final meshPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.34)
      ..strokeWidth = 1.0
      ..style = PaintingStyle.stroke;

    final fillPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.10)
      ..style = PaintingStyle.fill;

    // Center plumb line
    canvas.drawLine(
      Offset(cx, topY),
      Offset(cx, bottomY),
      Paint()
        ..color = AppColors.champagne.withValues(alpha: 0.26)
        ..strokeWidth = 1.0,
    );

    // Corner framing brackets
    const bracket = 22.0;
    canvas.drawPath(
      Path()
        ..moveTo(leftX, topY + bracket)
        ..lineTo(leftX, topY)
        ..lineTo(leftX + bracket * 1.4, topY)
        ..moveTo(rightX - bracket * 1.4, topY)
        ..lineTo(rightX, topY)
        ..lineTo(rightX, topY + bracket)
        ..moveTo(leftX, bottomY - bracket)
        ..lineTo(leftX, bottomY)
        ..lineTo(leftX + bracket * 1.4, bottomY)
        ..moveTo(rightX - bracket * 1.4, bottomY)
        ..lineTo(rightX, bottomY)
        ..lineTo(rightX, bottomY - bracket),
      railPaint,
    );

    // HEAD & FEET/SEAT rail labels
    _paintRailLabel(canvas, 'HEAD', Offset(leftX + 8, topY + 6));
    _paintRailLabel(
      canvas,
      isSeatedMode ? 'HIPS / SEAT' : 'FEET',
      Offset(leftX + 8, bottomY - 18),
    );

    if (isSeatedMode) {
      // Upper-body / wheelchair seated silhouette (head, shoulders, arms, torso to seat)
      final headH = h * 0.22;
      final headW = isSidePose ? h * 0.15 : h * 0.17;
      final headRect = Rect.fromCenter(
        center: Offset(cx, topY + headH * 0.56),
        width: headW,
        height: headH,
      );
      canvas.drawOval(headRect, fillPaint);
      canvas.drawOval(headRect, contourPaint);

      final neckY = topY + h * 0.255;
      final shoulderY = topY + h * 0.34;
      final chestY = topY + h * 0.53;
      final waistY = topY + h * 0.76;
      final seatY = bottomY - h * 0.03;

      final sw = isSidePose ? h * 0.14 : h * 0.24;
      final ww = isSidePose ? h * 0.12 : h * 0.17;
      final hw = isSidePose ? h * 0.16 : h * 0.21;

      final seatedBody = Path()
        ..moveTo(cx - (isSidePose ? h * 0.05 : h * 0.065), neckY)
        ..cubicTo(cx - sw * 0.7, shoulderY - 4, cx - sw, shoulderY,
            cx - sw * 1.04, shoulderY + h * 0.06)
        ..cubicTo(cx - ww * 1.05, waistY, cx - hw, seatY - 10, cx - hw, seatY)
        ..lineTo(cx + hw, seatY)
        ..cubicTo(cx + hw, seatY - 10, cx + ww * 1.05, waistY,
            cx + sw * 1.04, shoulderY + h * 0.06)
        ..cubicTo(cx + sw, shoulderY, cx + sw * 0.7, shoulderY - 4,
            cx + (isSidePose ? h * 0.05 : h * 0.065), neckY)
        ..close();

      canvas.drawPath(seatedBody, fillPaint);
      canvas.save();
      canvas.clipPath(seatedBody);
      for (final y in [shoulderY, chestY, waistY]) {
        canvas.drawLine(
            Offset(cx - sw * 1.4, y), Offset(cx + sw * 1.4, y), meshPaint);
      }
      canvas.restore();
      canvas.drawPath(seatedBody, contourPaint);
      return;
    }

    // Head oval
    final headH = h * 0.125;
    final headW = isSidePose ? h * 0.085 : h * 0.095;
    final headRect = Rect.fromCenter(
      center: Offset(cx, topY + headH * 0.56),
      width: headW,
      height: headH,
    );
    canvas.drawOval(headRect, fillPaint);
    canvas.drawOval(headRect, contourPaint);

    final neckY = topY + h * 0.145;
    final shoulderY = topY + h * 0.19;
    final chestY = topY + h * 0.295;
    final waistY = topY + h * 0.43;
    final hipY = topY + h * 0.525;
    final crotchY = topY + h * 0.565;
    final kneeY = topY + h * 0.765;
    final ankleY = bottomY - h * 0.03;

    if (!isSidePose) {
      final sw = h * 0.14;
      final ww = h * 0.09;
      final hw = h * 0.115;
      final aw = h * 0.038;
      final body = Path()
        ..moveTo(cx - h * 0.035, neckY)
        ..cubicTo(cx - sw * 0.65, shoulderY - 4, cx - sw, shoulderY,
            cx - sw * 1.05, shoulderY + h * 0.04)
        ..lineTo(cx - sw * 1.48, hipY - h * 0.02)
        ..lineTo(cx - sw * 1.24, hipY)
        ..lineTo(cx - sw * 0.78, chestY)
        ..cubicTo(cx - ww * 0.95, waistY, cx - hw, hipY * 0.97, cx - hw, hipY)
        ..lineTo(cx - hw * 0.72, kneeY)
        ..lineTo(cx - aw * 1.75, ankleY)
        ..lineTo(cx - aw * 2.15, bottomY)
        ..lineTo(cx - aw * 0.45, bottomY)
        ..lineTo(cx - aw * 0.35, crotchY)
        ..lineTo(cx + aw * 0.35, crotchY)
        ..lineTo(cx + aw * 0.45, bottomY)
        ..lineTo(cx + aw * 2.15, bottomY)
        ..lineTo(cx + aw * 1.75, ankleY)
        ..lineTo(cx + hw * 0.72, kneeY)
        ..lineTo(cx + hw, hipY)
        ..cubicTo(cx + hw, hipY * 0.97, cx + ww * 0.95, waistY, cx + sw * 0.78,
            chestY)
        ..lineTo(cx + sw * 1.24, hipY)
        ..lineTo(cx + sw * 1.48, hipY - h * 0.02)
        ..lineTo(cx + sw * 1.05, shoulderY + h * 0.04)
        ..cubicTo(cx + sw, shoulderY, cx + sw * 0.65, shoulderY - 4,
            cx + h * 0.035, neckY)
        ..close();
      canvas.drawPath(body, fillPaint);

      // Subtle polygonal measurement grid lines across torso (MTailor-style)
      canvas.save();
      canvas.clipPath(body);
      for (final y in [shoulderY, chestY, waistY, hipY, kneeY]) {
        canvas.drawLine(Offset(cx - sw * 1.5, y), Offset(cx + sw * 1.5, y), meshPaint);
      }
      canvas.drawLine(Offset(cx - sw, shoulderY), Offset(cx + hw, hipY), meshPaint);
      canvas.drawLine(Offset(cx + sw, shoulderY), Offset(cx - hw, hipY), meshPaint);
      canvas.restore();

      canvas.drawPath(body, contourPaint);
    } else {
      final sideBody = Path()
        ..moveTo(cx - h * 0.028, neckY)
        ..cubicTo(cx - h * 0.068, shoulderY, cx - h * 0.075, chestY,
            cx - h * 0.050, waistY)
        ..cubicTo(cx - h * 0.085, hipY, cx - h * 0.064, kneeY,
            cx - h * 0.040, bottomY)
        ..lineTo(cx + h * 0.068, bottomY)
        ..lineTo(cx + h * 0.044, ankleY)
        ..cubicTo(cx + h * 0.058, kneeY, cx + h * 0.072, hipY,
            cx + h * 0.054, waistY)
        ..cubicTo(cx + h * 0.082, chestY, cx + h * 0.065, shoulderY,
            cx + h * 0.028, neckY)
        ..close();
      canvas.drawPath(sideBody, fillPaint);

      canvas.save();
      canvas.clipPath(sideBody);
      for (final y in [shoulderY, chestY, waistY, hipY, kneeY]) {
        canvas.drawLine(Offset(cx - h * 0.1, y), Offset(cx + h * 0.1, y), meshPaint);
      }
      canvas.restore();

      canvas.drawPath(sideBody, contourPaint);
    }
  }

  void _paintRailLabel(Canvas canvas, String text, Offset offset) {
    final tp = TextPainter(
      text: TextSpan(
        text: text,
        style: AppTextStyles.label(
          fontSize: 10,
          color: AppColors.champagne,
          fontWeight: FontWeight.w700,
        ),
      ),
      textDirection: TextDirection.ltr,
    )..layout();
    tp.paint(canvas, offset);
  }

  @override
  bool shouldRepaint(covariant _AnatomicalSilhouettePainter oldDelegate) =>
      oldDelegate.isSidePose != isSidePose ||
      oldDelegate.isSeatedMode != isSeatedMode ||
      oldDelegate.topInset != topInset ||
      oldDelegate.bottomInset != bottomInset;
}
