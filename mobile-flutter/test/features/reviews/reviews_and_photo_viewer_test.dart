import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/reviews/data/review_repository.dart';
import 'package:tailorfit_mobile/features/reviews/domain/entities/review_entities.dart';
import 'package:tailorfit_mobile/features/reviews/presentation/state/review_providers.dart';
import 'package:tailorfit_mobile/features/reviews/presentation/widgets/write_review_sheet.dart';

class _FakeReviewRepository implements ReviewRepository {
  int? lastRating;
  ReviewCondition? lastCondition;
  String? lastComment;
  int uploadedPhotos = 0;

  /// Makes this upload, counting from 1, fail once.
  int? failUploadNumber;
  int _uploadCalls = 0;

  @override
  Future<DesignReviewsPage> listDesignReviews(
    String designId, {
    int page = 1,
    int pageSize = 20,
  }) async =>
      const DesignReviewsPage();

  @override
  Future<DesignReview?> getMyOrderReview(String orderId) async => DesignReview(
        reviewId: 'REV-1',
        orderId: orderId,
        tailorId: 'TLR-1',
        customerName: 'Ada O.',
        rating: lastRating ?? 5,
        condition: ReviewCondition.good,
        photos: [
          for (var i = 0; i < uploadedPhotos; i++)
            ReviewPhoto(
              photoId: 'RPH-$i',
              uploadedAtUtc: DateTime.utc(2026, 12, 24),
            ),
        ],
        createdAtUtc: DateTime.utc(2026, 12, 24),
        updatedAtUtc: DateTime.utc(2026, 12, 24),
      );

  @override
  Future<DesignReview> submitOrderReview({
    required String orderId,
    required int rating,
    required ReviewCondition condition,
    String? comment,
  }) async {
    lastRating = rating;
    lastCondition = condition;
    lastComment = comment;
    return DesignReview(
      reviewId: 'REV-1',
      orderId: orderId,
      designId: 'DSN-1',
      tailorId: 'TLR-1',
      customerName: 'Ada O.',
      rating: rating,
      condition: condition,
      comment: comment,
      createdAtUtc: DateTime.utc(2026, 12, 24),
      updatedAtUtc: DateTime.utc(2026, 12, 24),
    );
  }

  @override
  Future<void> uploadReviewPhoto({
    required String orderId,
    required Uint8List bytes,
    required String contentType,
  }) async {
    _uploadCalls++;
    if (_uploadCalls == failUploadNumber) {
      throw const NetworkFailure();
    }
    uploadedPhotos++;
  }

  @override
  Future<void> deleteReviewPhoto({
    required String orderId,
    required String photoId,
  }) async {}
}

/// A 1x1 PNG.
final _photoBytes = Uint8List.fromList([
  0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
  0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
  0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
  0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
  0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
  0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
  0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
  0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
  0x42, 0x60, 0x82,
]);

Future<void> _openSheet(WidgetTester tester, ReviewRepository repo) async {
  await tester.pumpWidget(
    ProviderScope(
      overrides: [
        reviewRepositoryProvider.overrideWithValue(repo),
        reviewPhotoPickerProvider.overrideWithValue(
          (_) async => (bytes: _photoBytes, contentType: 'image/png'),
        ),
      ],
      child: MaterialApp(
        home: Scaffold(
          body: Builder(
            builder: (context) => ElevatedButton(
              onPressed: () => WriteReviewSheet.show(
                context,
                orderId: 'ORD-1',
                designId: 'DSN-1',
              ),
              child: const Text('Open'),
            ),
          ),
        ),
      ),
    ),
  );
  await tester.tap(find.text('Open'));
  await tester.pumpAndSettle();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets(
      'WriteReviewSheet submits star rating, condition, comment, and uploads received-item photo',
      (tester) async {
    final repo = _FakeReviewRepository();
    await _openSheet(tester, repo);

    await tester.tap(find.byKey(const Key('review_star_4')));
    await tester.tap(find.byKey(const Key('review_condition_Good')));
    await tester.enterText(
      find.byKey(const Key('review_comment_field')),
      'Fits beautifully and beadwork matches the photo!',
    );
    await tester.tap(find.byKey(const Key('review_add_gallery_photo')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(find.byKey(const Key('submit_review_button')));
    await tester.tap(find.byKey(const Key('submit_review_button')));
    await tester.pumpAndSettle();

    expect(repo.lastRating, 4);
    expect(repo.lastCondition, ReviewCondition.good);
    expect(repo.lastComment, 'Fits beautifully and beadwork matches the photo!');
    expect(repo.uploadedPhotos, 1);
  });

  testWidgets('Trying again after a failed photo sends only the photos left',
      (tester) async {
    final repo = _FakeReviewRepository()..failUploadNumber = 2;
    await _openSheet(tester, repo);

    for (var i = 0; i < 2; i++) {
      final add = find.byKey(const Key('review_add_gallery_photo'));
      await tester.ensureVisible(add);
      await tester.tap(add);
      await tester.pumpAndSettle();
    }
    final submit = find.byKey(const Key('submit_review_button'));
    await tester.ensureVisible(submit);
    await tester.tap(submit);
    await tester.pumpAndSettle();

    expect(repo.uploadedPhotos, 1);
    expect(submit, findsOneWidget);

    await tester.ensureVisible(submit);
    await tester.tap(submit);
    await tester.pumpAndSettle();

    expect(repo.uploadedPhotos, 2);
    expect(submit, findsNothing);
  });
}
