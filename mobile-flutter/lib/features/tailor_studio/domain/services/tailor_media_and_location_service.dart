import 'dart:io';
import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:geolocator/geolocator.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/errors/app_failure.dart';
import '../entities/tailor_studio_entities.dart';

abstract interface class ShopLocationService {
  Future<ShopCoordinates> getCurrentLocation();
}

class GeolocatorShopLocationService implements ShopLocationService {
  @override
  Future<ShopCoordinates> getCurrentLocation() async {
    final enabled = await Geolocator.isLocationServiceEnabled();
    if (!enabled) {
      throw const ValidationFailure(
        'Location services are turned off. Enable GPS or enter coordinates manually.',
      );
    }

    var permission = await Geolocator.checkPermission();
    if (permission == LocationPermission.denied) {
      permission = await Geolocator.requestPermission();
    }
    if (permission == LocationPermission.denied ||
        permission == LocationPermission.deniedForever) {
      throw const ForbiddenFailure(
        'Location permission was denied. Allow location access or enter coordinates manually.',
      );
    }

    final position = await Geolocator.getCurrentPosition(
      locationSettings: const LocationSettings(
        accuracy: LocationAccuracy.high,
        timeLimit: Duration(seconds: 15),
      ),
    );
    return ShopCoordinates(
      latitude: double.parse(position.latitude.toStringAsFixed(6)),
      longitude: double.parse(position.longitude.toStringAsFixed(6)),
    );
  }
}

abstract interface class StudioFilePickerService {
  Future<PickedUploadFile?> pickImage({
    required bool fromCamera,
    bool allowWebp = true,
  });

  Future<PickedUploadFile?> pickVideo({
    required bool fromCamera,
  });

  Future<PickedUploadFile?> pickKycPdf();
}

class DeviceStudioFilePickerService implements StudioFilePickerService {
  final ImagePicker _imagePicker;

  DeviceStudioFilePickerService({ImagePicker? imagePicker})
      : _imagePicker = imagePicker ?? ImagePicker();

  @override
  Future<PickedUploadFile?> pickImage({
    required bool fromCamera,
    bool allowWebp = true,
  }) async {
    final picked = await _imagePicker.pickImage(
      source: fromCamera ? ImageSource.camera : ImageSource.gallery,
      maxWidth: 2048,
      maxHeight: 2048,
      imageQuality: 88,
    );
    if (picked == null) return null;

    final bytes = await picked.readAsBytes();
    final contentType = detectImageContentType(
      fileName: picked.name,
      mimeType: picked.mimeType,
      bytes: bytes,
      allowWebp: allowWebp,
    );
    return PickedUploadFile(
      bytes: bytes,
      contentType: contentType,
      fileName: picked.name,
    );
  }

  static const int maxVideoBytes = 50 * 1024 * 1024; // 50 MB

  @override
  Future<PickedUploadFile?> pickVideo({
    required bool fromCamera,
  }) async {
    final picked = await _imagePicker.pickVideo(
      source: fromCamera ? ImageSource.camera : ImageSource.gallery,
      maxDuration: const Duration(minutes: 2),
    );
    if (picked == null) return null;

    // Checked before reading: a long phone video can be larger than memory.
    if (await picked.length() > maxVideoBytes) {
      throw const ValidationFailure(
        'Video is too large. Please keep showcase videos under 50 MB.',
      );
    }
    final bytes = await picked.readAsBytes();
    if (bytes.isEmpty) {
      throw const ValidationFailure('Could not read the selected video file.');
    }

    final contentType = detectVideoContentType(
      fileName: picked.name,
      mimeType: picked.mimeType,
    );
    return PickedUploadFile(
      bytes: bytes,
      contentType: contentType,
      fileName: picked.name,
    );
  }

  static String detectVideoContentType({
    required String fileName,
    String? mimeType,
  }) {
    final normalizedMime = mimeType?.trim().toLowerCase();
    if (normalizedMime == 'video/mp4' ||
        normalizedMime == 'video/quicktime' ||
        normalizedMime == 'video/webm') {
      return normalizedMime!;
    }
    final lowerName = fileName.toLowerCase();
    if (lowerName.endsWith('.mp4') || lowerName.endsWith('.m4v')) {
      return 'video/mp4';
    }
    if (lowerName.endsWith('.mov')) return 'video/quicktime';
    if (lowerName.endsWith('.webm')) return 'video/webm';
    throw const ValidationFailure(
      'Unsupported video format. Please select an MP4, MOV, or WebM video.',
    );
  }

  @override
  Future<PickedUploadFile?> pickKycPdf() async {
    final result = await FilePicker.platform.pickFiles(
      type: FileType.custom,
      allowedExtensions: const ['pdf'],
      withData: true,
    );
    if (result == null || result.files.isEmpty) return null;
    final file = result.files.first;
    var bytes = file.bytes;
    if (bytes == null && file.path != null) {
      bytes = await File(file.path!).readAsBytes();
    }
    if (bytes == null || bytes.isEmpty) {
      throw const ValidationFailure('Could not read the selected PDF file.');
    }
    return PickedUploadFile(
      bytes: bytes,
      contentType: 'application/pdf',
      fileName: file.name,
    );
  }

  /// Resolves a contract-supported image MIME type matching the actual bytes
  /// first (since Android's picker can re-encode WebP to JPEG/PNG while keeping
  /// the `.webp` filename), falling back to MIME type and filename extension
  /// only when [bytes] are not provided. Throws [ValidationFailure] for
  /// unsupported formats (e.g. HEIC, GIF, or WebP when [allowWebp] is false).
  static String detectImageContentType({
    required String fileName,
    String? mimeType,
    Uint8List? bytes,
    bool allowWebp = true,
  }) {
    final supportedHint = allowWebp
        ? 'Unsupported image format. Please select a JPEG, PNG, or WebP image.'
        : 'Unsupported image format. Please select a JPEG or PNG image.';

    if (bytes != null) {
      if (bytes.length >= 3 &&
          bytes[0] == 0xFF &&
          bytes[1] == 0xD8 &&
          bytes[2] == 0xFF) {
        return 'image/jpeg';
      }
      if (bytes.length >= 8 &&
          bytes[0] == 0x89 &&
          bytes[1] == 0x50 &&
          bytes[2] == 0x4E &&
          bytes[3] == 0x47 &&
          bytes[4] == 0x0D &&
          bytes[5] == 0x0A &&
          bytes[6] == 0x1A &&
          bytes[7] == 0x0A) {
        return 'image/png';
      }
      if (bytes.length >= 12 &&
          bytes[0] == 0x52 &&
          bytes[1] == 0x49 &&
          bytes[2] == 0x46 &&
          bytes[3] == 0x46 &&
          bytes[8] == 0x57 &&
          bytes[9] == 0x45 &&
          bytes[10] == 0x42 &&
          bytes[11] == 0x50) {
        if (allowWebp) return 'image/webp';
        throw ValidationFailure(supportedHint);
      }
      throw ValidationFailure(supportedHint);
    }

    final normalizedMime = mimeType?.trim().toLowerCase();
    if (normalizedMime == 'image/png') return 'image/png';
    if (normalizedMime == 'image/webp') {
      if (allowWebp) return 'image/webp';
      throw ValidationFailure(supportedHint);
    }
    if (normalizedMime == 'image/jpeg' || normalizedMime == 'image/jpg') {
      return 'image/jpeg';
    }

    final lowerName = fileName.toLowerCase();
    if (lowerName.endsWith('.png')) return 'image/png';
    if (lowerName.endsWith('.jpg') || lowerName.endsWith('.jpeg')) {
      return 'image/jpeg';
    }
    if (lowerName.endsWith('.webp')) {
      if (allowWebp) return 'image/webp';
      throw ValidationFailure(supportedHint);
    }
    throw ValidationFailure(supportedHint);
  }
}
