import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

typedef PickedPhoto = ({Uint8List bytes, String contentType});
typedef CameraPhotoPicker = Future<PickedPhoto?> Function();

/// Opens the camera and returns the photo, or null when the person backs out.
final cameraPhotoPickerProvider = Provider<CameraPhotoPicker>((ref) {
  final picker = ImagePicker();
  return () async {
    final file = await picker.pickImage(
      source: ImageSource.camera,
      imageQuality: 85,
      maxWidth: 1800,
    );
    if (file == null) return null;
    final bytes = await file.readAsBytes();
    final lower = file.name.toLowerCase();
    final contentType = lower.endsWith('.png')
        ? 'image/png'
        : lower.endsWith('.webp')
            ? 'image/webp'
            : lower.endsWith('.heic')
                ? 'image/heic'
                : 'image/jpeg';
    return (bytes: bytes, contentType: contentType);
  };
});
