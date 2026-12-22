import 'dart:async';
import 'dart:io';
import 'dart:typed_data';

import 'package:camera/camera.dart';
import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/services/scan_photo_capture_service.dart';

/// Result returned by [FullScreenScanCameraPage] containing captured Front and
/// Side ephemeral scan photos (still never saved to gallery per NDPA).
class GuidedCameraStudioResult {
  final CapturedScanPhoto? frontPhoto;
  final CapturedScanPhoto? sidePhoto;

  const GuidedCameraStudioResult({this.frontPhoto, this.sidePhoto});
}

/// Full-screen professional body-scan camera studio with anatomical silhouette
/// overlays, flash control, self-timer countdown, and instant photo review.
class FullScreenScanCameraPage extends StatefulWidget {
  final ScanPhotoPose initialPose;
  final bool hasFrontAlready;
  final bool hasSideAlready;

  const FullScreenScanCameraPage({
    super.key,
    this.initialPose = ScanPhotoPose.front,
    this.hasFrontAlready = false,
    this.hasSideAlready = false,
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
  int _timerSeconds = 3;
  int _countdown = 0;
  bool _capturing = false;

  CapturedScanPhoto? _pendingReview;
  Uint8List? _pendingReviewBytes;
  CapturedScanPhoto? _acceptedFront;
  CapturedScanPhoto? _acceptedSide;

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
      final preferred = cameras.firstWhere(
        (c) => c.lensDirection == CameraLensDirection.back,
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

  Future<void> _snap() async {
    final ctrl = _controller;
    if (_capturing || ctrl == null || !ctrl.value.isInitialized) return;
    setState(() => _capturing = true);

    try {
      if (_timerSeconds > 0) {
        for (var rem = _timerSeconds; rem > 0; rem--) {
          if (!mounted) return;
          setState(() => _countdown = rem);
          await Future<void>.delayed(const Duration(seconds: 1));
        }
        if (!mounted) return;
        setState(() => _countdown = 0);
      }

      final xfile = await ctrl.takePicture();
      final bytes = await File(xfile.path).readAsBytes();
      final captured = CapturedScanPhoto(
        pose: _pose,
        tempFilePath: xfile.path,
        bytes: bytes,
      );
      if (!mounted) {
        await captured.deleteFromDevice();
        return;
      }
      setState(() {
        _pendingReview = captured;
        _pendingReviewBytes = bytes;
        _capturing = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _capturing = false;
        _countdown = 0;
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

    if (photo.pose == ScanPhotoPose.front) {
      await _acceptedFront?.deleteFromDevice();
      _acceptedFront = photo;
    } else {
      await _acceptedSide?.deleteFromDevice();
      _acceptedSide = photo;
    }

    final hasFront = _acceptedFront != null || widget.hasFrontAlready;
    final hasSide = _acceptedSide != null || widget.hasSideAlready;

    if (hasFront && !hasSide && photo.pose == ScanPhotoPose.front) {
      setState(() {
        _pendingReview = null;
        _pendingReviewBytes = null;
        _pose = ScanPhotoPose.side;
      });
      return;
    }

    if (!mounted) return;
    Navigator.of(context).pop(
      GuidedCameraStudioResult(
        frontPhoto: _acceptedFront,
        sidePhoto: _acceptedSide,
      ),
    );
  }

  Future<void> _closeStudio() async {
    await _pendingReview?.deleteFromDevice();
    if (!mounted) return;
    if (_acceptedFront != null || _acceptedSide != null) {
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
    unawaited(_pendingReview?.deleteFromDevice());
    _controller?.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final ctrl = _controller;
    final isSide = _pose == ScanPhotoPose.side;

    return Scaffold(
      backgroundColor: Colors.black,
      body: SafeArea(
        child: Stack(
          fit: StackFit.expand,
          children: [
            if (_pendingReviewBytes != null)
              Positioned.fill(
                child: Image.memory(
                  _pendingReviewBytes!,
                  fit: BoxFit.contain,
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
                        size: 52,
                      ),
                      const SizedBox(height: 12),
                      Text(
                        _initializing
                            ? 'Starting Guided Studio Camera…'
                            : (_error ?? 'Camera unavailable'),
                        textAlign: TextAlign.center,
                        style: AppTextStyles.body(color: AppColors.ivory),
                      ),
                    ],
                  ),
                ),
              ),
            if (_pendingReviewBytes == null &&
                ctrl != null &&
                ctrl.value.isInitialized)
              Positioned.fill(
                child: IgnorePointer(
                  child: CustomPaint(
                    painter: _AnatomicalSilhouettePainter(isSidePose: isSide),
                  ),
                ),
              ),
            // Top Studio Bar
            Positioned(
              top: 10,
              left: 12,
              right: 12,
              child: Row(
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
                      color: Colors.black.withValues(alpha: 0.62),
                      borderRadius: BorderRadius.circular(99),
                      border: Border.all(
                        color: AppColors.champagne.withValues(alpha: 0.55),
                      ),
                    ),
                    child: Text(
                      isSide ? 'STEP 2 OF 2 · SIDE POSE' : 'STEP 1 OF 2 · FRONT POSE',
                      style: AppTextStyles.label(
                        fontSize: 11.5,
                        color: AppColors.champagne,
                        fontWeight: FontWeight.w700,
                      ),
                    ),
                  ),
                  const Spacer(),
                  if (_pendingReviewBytes == null) ...[
                    _GlassCircleButton(
                      icon: switch (_flashMode) {
                        FlashMode.auto => Icons.flash_auto_rounded,
                        FlashMode.torch => Icons.flash_on_rounded,
                        _ => Icons.flash_off_rounded,
                      },
                      tooltip: 'Toggle flash',
                      onPressed: _cycleFlash,
                    ),
                    const SizedBox(width: 8),
                    _GlassCircleButton(
                      icon: Icons.cameraswitch_rounded,
                      tooltip: 'Flip camera',
                      onPressed: _cameras.length > 1 ? _flipCamera : null,
                    ),
                  ] else
                    const SizedBox(width: 44),
                ],
              ),
            ),
            // Coaching banner
            if (_pendingReviewBytes == null)
              Positioned(
                top: 66,
                left: 18,
                right: 18,
                child: Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 14, vertical: 9),
                  decoration: BoxDecoration(
                    color: Colors.black.withValues(alpha: 0.58),
                    borderRadius: BorderRadius.circular(14),
                  ),
                  child: Text(
                    isSide
                        ? 'Turn 90° sideways · Heels together · Fit crown to feet between the gold rails.'
                        : 'Stand 2–3 m back facing camera · Arms slightly away from sides · Fit crown to feet.',
                    textAlign: TextAlign.center,
                    style: AppTextStyles.body(
                      fontSize: 12.5,
                      color: AppColors.ivory,
                    ),
                  ),
                ),
              ),
            if (_countdown > 0)
              Positioned.fill(
                child: ColoredBox(
                  color: Colors.black.withValues(alpha: 0.45),
                  child: Center(
                    child: Text(
                      '$_countdown',
                      style: AppTextStyles.display(
                        fontSize: 96,
                        color: AppColors.champagne,
                      ),
                    ),
                  ),
                ),
              ),
            // Bottom Controls or Review Bar
            Positioned(
              left: 0,
              right: 0,
              bottom: 0,
              child: Container(
                padding: const EdgeInsets.fromLTRB(20, 16, 20, 22),
                decoration: BoxDecoration(
                  gradient: LinearGradient(
                    begin: Alignment.topCenter,
                    end: Alignment.bottomCenter,
                    colors: [
                      Colors.transparent,
                      Colors.black.withValues(alpha: 0.88),
                    ],
                  ),
                ),
                child: _pendingReviewBytes != null
                    ? Column(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Text(
                            'Is your full body from head to feet clearly visible?',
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
                                        : 'Use Photo',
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
                          // Timer selector pills
                          Row(
                            mainAxisAlignment: MainAxisAlignment.center,
                            children: [
                              const Icon(
                                Icons.timer_outlined,
                                size: 16,
                                color: AppColors.champagne,
                              ),
                              const SizedBox(width: 8),
                              for (final sec in const [0, 3, 10])
                                Padding(
                                  padding: const EdgeInsets.only(right: 8),
                                  child: GestureDetector(
                                    onTap: _capturing
                                        ? null
                                        : () =>
                                            setState(() => _timerSeconds = sec),
                                    child: Container(
                                      padding: const EdgeInsets.symmetric(
                                        horizontal: 12,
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
                                          fontSize: 12,
                                          color: _timerSeconds == sec
                                              ? AppColors.oxbloodDeep
                                              : AppColors.ivory,
                                          fontWeight: FontWeight.w700,
                                        ),
                                      ),
                                    ),
                                  ),
                                ),
                            ],
                          ),
                          const SizedBox(height: 16),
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
                                  width: 78,
                                  height: 78,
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
                                      size: 30,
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
        width: 78,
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

/// Sculpted anatomical body alignment guide with crown/feet rails, corner
/// framing brackets, vertical center plumb line, and smooth Front/Side human
/// figure contours.
class _AnatomicalSilhouettePainter extends CustomPainter {
  final bool isSidePose;

  const _AnatomicalSilhouettePainter({required this.isSidePose});

  @override
  void paint(Canvas canvas, Size size) {
    final railPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.9)
      ..strokeWidth = 2.0
      ..style = PaintingStyle.stroke;

    final contourPaint = Paint()
      ..color = AppColors.ivory.withValues(alpha: 0.85)
      ..strokeWidth = 2.0
      ..style = PaintingStyle.stroke
      ..strokeCap = StrokeCap.round
      ..strokeJoin = StrokeJoin.round;

    final fillPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.1)
      ..style = PaintingStyle.fill;

    final plumbPaint = Paint()
      ..color = AppColors.champagne.withValues(alpha: 0.3)
      ..strokeWidth = 1.0;

    final topY = size.height * 0.18;
    final bottomY = size.height * 0.78;
    final h = bottomY - topY;
    final cx = size.width / 2;

    // Subtle vertical center axis
    canvas.drawLine(Offset(cx, topY - 10), Offset(cx, bottomY + 10), plumbPaint);

    // Crown & Feet rails with corner brackets
    final leftX = size.width * 0.14;
    final rightX = size.width * 0.86;
    const bracket = 18.0;

    // Top-left & Top-right brackets
    canvas.drawPath(
      Path()
        ..moveTo(leftX, topY + bracket)
        ..lineTo(leftX, topY)
        ..lineTo(leftX + bracket * 1.5, topY)
        ..moveTo(rightX - bracket * 1.5, topY)
        ..lineTo(rightX, topY)
        ..lineTo(rightX, topY + bracket),
      railPaint,
    );
    // Bottom-left & Bottom-right brackets
    canvas.drawPath(
      Path()
        ..moveTo(leftX, bottomY - bracket)
        ..lineTo(leftX, bottomY)
        ..lineTo(leftX + bracket * 1.5, bottomY)
        ..moveTo(rightX - bracket * 1.5, bottomY)
        ..lineTo(rightX, bottomY)
        ..lineTo(rightX, bottomY - bracket),
      railPaint,
    );

    // Head oval
    final headH = h * 0.125;
    final headW = isSidePose ? h * 0.085 : h * 0.092;
    final headRect = Rect.fromCenter(
      center: Offset(cx, topY + headH * 0.55),
      width: headW,
      height: headH,
    );
    canvas.drawOval(headRect, fillPaint);
    canvas.drawOval(headRect, contourPaint);

    // Anatomical torso + legs silhouette
    final neckY = topY + h * 0.145;
    final shoulderY = topY + h * 0.19;
    final chestY = topY + h * 0.29;
    final waistY = topY + h * 0.42;
    final hipY = topY + h * 0.52;
    final crotchY = topY + h * 0.56;
    final kneeY = topY + h * 0.76;
    final ankleY = bottomY - h * 0.03;

    if (!isSidePose) {
      final sw = h * 0.135;
      final ww = h * 0.088;
      final hw = h * 0.11;
      final aw = h * 0.038;
      final body = Path()
        ..moveTo(cx - h * 0.035, neckY)
        ..cubicTo(cx - sw * 0.65, shoulderY - 4, cx - sw, shoulderY,
            cx - sw * 1.05, shoulderY + h * 0.04)
        // Left outer arm slightly away from body
        ..lineTo(cx - sw * 1.45, hipY - h * 0.02)
        ..lineTo(cx - sw * 1.25, hipY)
        // Left armpit & torso contour
        ..lineTo(cx - sw * 0.78, chestY)
        ..cubicTo(cx - ww * 0.95, waistY, cx - hw, hipY * 0.96, cx - hw, hipY)
        // Left leg down to foot
        ..lineTo(cx - hw * 0.72, kneeY)
        ..lineTo(cx - aw * 1.7, ankleY)
        ..lineTo(cx - aw * 2.1, bottomY)
        ..lineTo(cx - aw * 0.45, bottomY)
        ..lineTo(cx - aw * 0.35, crotchY)
        ..lineTo(cx + aw * 0.35, crotchY)
        ..lineTo(cx + aw * 0.45, bottomY)
        ..lineTo(cx + aw * 2.1, bottomY)
        ..lineTo(cx + aw * 1.7, ankleY)
        ..lineTo(cx + hw * 0.72, kneeY)
        ..lineTo(cx + hw, hipY)
        ..cubicTo(cx + hw, hipY * 0.96, cx + ww * 0.95, waistY, cx + sw * 0.78,
            chestY)
        ..lineTo(cx + sw * 1.25, hipY)
        ..lineTo(cx + sw * 1.45, hipY - h * 0.02)
        ..lineTo(cx + sw * 1.05, shoulderY + h * 0.04)
        ..cubicTo(cx + sw, shoulderY, cx + sw * 0.65, shoulderY - 4,
            cx + h * 0.035, neckY)
        ..close();
      canvas.drawPath(body, fillPaint);
      canvas.drawPath(body, contourPaint);
    } else {
      // Natural side-profile silhouette (facing right)
      final sideBody = Path()
        ..moveTo(cx - h * 0.028, neckY)
        ..cubicTo(cx - h * 0.065, shoulderY, cx - h * 0.072, chestY,
            cx - h * 0.048, waistY)
        ..cubicTo(cx - h * 0.082, hipY, cx - h * 0.062, kneeY,
            cx - h * 0.038, bottomY)
        ..lineTo(cx + h * 0.065, bottomY)
        ..lineTo(cx + h * 0.042, ankleY)
        ..cubicTo(cx + h * 0.055, kneeY, cx + h * 0.068, hipY,
            cx + h * 0.052, waistY)
        ..cubicTo(cx + h * 0.078, chestY, cx + h * 0.062, shoulderY,
            cx + h * 0.028, neckY)
        ..close();
      canvas.drawPath(sideBody, fillPaint);
      canvas.drawPath(sideBody, contourPaint);
    }
  }

  @override
  bool shouldRepaint(covariant _AnatomicalSilhouettePainter oldDelegate) =>
      oldDelegate.isSidePose != isSidePose;
}
