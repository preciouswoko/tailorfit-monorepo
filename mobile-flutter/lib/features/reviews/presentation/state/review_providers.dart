import 'dart:typed_data';

import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/network/api_client.dart';
import '../../data/review_repository.dart';
import '../../domain/entities/review_entities.dart';

final reviewRepositoryProvider = Provider<ReviewRepository>((ref) {
  return ReviewRepositoryImpl(ref.watch(apiClientProvider));
});

final designReviewsProvider = FutureProvider.autoDispose
    .family<DesignReviewsPage, String>((ref, designId) {
  return ref.watch(reviewRepositoryProvider).listDesignReviews(designId);
});

final orderReviewProvider =
    FutureProvider.autoDispose.family<DesignReview?, String>((ref, orderId) {
  return ref.watch(reviewRepositoryProvider).getMyOrderReview(orderId);
});

typedef PickedReviewPhoto = ({Uint8List bytes, String contentType});
typedef ReviewPhotoPicker = Future<PickedReviewPhoto?> Function(
  ImageSource source,
);

final reviewPhotoPickerProvider = Provider<ReviewPhotoPicker>((ref) {
  final picker = ImagePicker();
  return (source) async {
    final file = await picker.pickImage(
      source: source,
      imageQuality: 85,
      maxWidth: 1600,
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
