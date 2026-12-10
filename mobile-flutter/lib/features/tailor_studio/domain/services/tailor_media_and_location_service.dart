import 'dart:io';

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
      allowWebp: allowWebp,
    );
    return PickedUploadFile(
      bytes: bytes,
      contentType: contentType,
      fileName: picked.name,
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

  /// Resolves a contract-supported image MIME type matching the file.
  static String detectImageContentType({
    required String fileName,
    String? mimeType,
    bool allowWebp = true,
  }) {
    final normalizedMime = mimeType?.trim().toLowerCase();
    if (normalizedMime == 'image/png') return 'image/png';
    if (normalizedMime == 'image/webp' && allowWebp) return 'image/webp';
    if (normalizedMime == 'image/jpeg' || normalizedMime == 'image/jpg') {
      return 'image/jpeg';
    }

    final lowerName = fileName.toLowerCase();
    if (lowerName.endsWith('.png')) return 'image/png';
    if (lowerName.endsWith('.webp') && allowWebp) return 'image/webp';
    return 'image/jpeg';
  }
}
