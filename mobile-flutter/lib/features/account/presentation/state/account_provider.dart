import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/network/api_client.dart';
import '../../../../core/storage/token_storage.dart';
import '../../data/account_repository.dart';
import '../../domain/entities/user_profile.dart';

final accountRepositoryProvider = Provider<AccountRepository>((ref) {
  return AccountRepositoryImpl(
    ref.watch(apiClientProvider),
    tokenStorage: ref.watch(tokenStorageProvider),
  );
});

final myUserProfileProvider = FutureProvider<UserProfile>((ref) async {
  return ref.watch(accountRepositoryProvider).getMyProfile();
});

typedef PickedProfilePhoto = ({Uint8List bytes, String contentType});
typedef ProfilePhotoPicker = Future<PickedProfilePhoto?> Function(
  ImageSource source,
);

final profilePhotoPickerProvider = Provider<ProfilePhotoPicker>((ref) {
  final picker = ImagePicker();
  return (source) async {
    final file = await picker.pickImage(
      source: source,
      imageQuality: 85,
      maxWidth: 1200,
    );
    if (file == null) return null;
    final bytes = await file.readAsBytes();
    final lower = file.name.toLowerCase();
    final contentType = lower.endsWith('.png')
        ? 'image/png'
        : lower.endsWith('.webp')
            ? 'image/webp'
            : 'image/jpeg';
    return (bytes: bytes, contentType: contentType);
  };
});
