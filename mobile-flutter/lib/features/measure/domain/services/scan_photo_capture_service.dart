import 'dart:io';
import 'dart:typed_data';

import 'package:camera/camera.dart';

enum ScanPhotoPose {
  front('Front View'),
  side('Side View');

  final String label;
  const ScanPhotoPose(this.label);
}

/// Ephemeral photo captured for Quick Scan upload.
/// Per NDPA policy, call [deleteFromDevice] immediately after upload or cancel
/// so scan photos are never kept on the device.
class CapturedScanPhoto {
  final ScanPhotoPose pose;
  final String? tempFilePath;
  Uint8List? _bytes;
  bool _deleted = false;

  CapturedScanPhoto({
    required this.pose,
    this.tempFilePath,
    Uint8List? bytes,
  }) : _bytes = bytes;

  bool get isDeleted => _deleted;

  Future<Uint8List> readBytes() async {
    if (_deleted) {
      throw StateError('Captured photo has already been deleted from device.');
    }
    if (_bytes != null) return _bytes!;
    if (tempFilePath != null) {
      return File(tempFilePath!).readAsBytes();
    }
    throw StateError('No photo data available.');
  }

  /// Removes any temporary file on disk and clears in-memory bytes.
  Future<void> deleteFromDevice() async {
    if (_deleted) return;
    _deleted = true;
    final bytes = _bytes;
    if (bytes != null) {
      bytes.fillRange(0, bytes.length, 0);
      _bytes = null;
    }
    if (tempFilePath != null && tempFilePath!.isNotEmpty) {
      try {
        final file = File(tempFilePath!);
        if (await file.exists()) {
          await file.delete();
        }
      } catch (_) {
        // Best-effort deletion if OS already purged temp cache.
      }
    }
  }
}

abstract interface class ScanPhotoCaptureService {
  Future<CapturedScanPhoto> capturePhoto({
    required ScanPhotoPose pose,
    CameraController? controller,
  });
}

/// Captures a JPEG photo into a temporary cache file using `camera` (never saved to gallery).
class CameraScanPhotoCaptureService implements ScanPhotoCaptureService {
  @override
  Future<CapturedScanPhoto> capturePhoto({
    required ScanPhotoPose pose,
    CameraController? controller,
  }) async {
    if (controller == null || !controller.value.isInitialized) {
      throw StateError(
        'Camera is not ready. Please allow camera access and try again.',
      );
    }
    final xfile = await controller.takePicture();
    return CapturedScanPhoto(
      pose: pose,
      tempFilePath: xfile.path,
    );
  }
}
