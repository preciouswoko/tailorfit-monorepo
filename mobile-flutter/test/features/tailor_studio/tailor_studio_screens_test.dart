import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/repositories/tailor_studio_repository.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/services/tailor_media_and_location_service.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/pages/tailor_design_form_page.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/pages/tailor_kyc_page.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/pages/tailor_profile_form_page.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/state/tailor_studio_providers.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/widgets/verification_status_banner.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _FakeTailorStudioRepository implements TailorStudioRepository {
  TailorProfile? profile;
  SaveTailorProfileInput? lastSavedProfileInput;
  SaveDesignInput? lastSavedDesignInput;
  ValidationFailure? submitKycValidationError;
  TailorDesign? design;
  int publishCalls = 0;
  int deleteDesignPhotoCalls = 0;
  int uploadDesignVideoCalls = 0;
  int deleteDesignVideoCalls = 0;

  _FakeTailorStudioRepository({this.profile});

  @override
  Future<TailorProfile?> getMyProfile() async => profile;

  @override
  Future<TailorProfile> saveMyProfile(SaveTailorProfileInput input) async {
    lastSavedProfileInput = input;
    profile = TailorProfile(
      tailorId: 't-1',
      userId: 'u-1',
      businessName: input.businessName,
      bio: input.bio,
      address: input.address,
      latitude: input.latitude,
      longitude: input.longitude,
      priceBand: input.priceBand,
      leadTimeDays: input.leadTimeDays,
      socialHandles: input.socialHandles,
      status: profile?.status ?? VerificationStatus.draft,
      photos: profile?.photos ?? const [],
      kycDocuments: profile?.kycDocuments ?? const [],
      missingKycDocuments: profile?.missingKycDocuments ??
          const [KycDocumentType.governmentId, KycDocumentType.portfolio],
    );
    return profile!;
  }

  @override
  Future<void> uploadShowcasePhoto(PickedUploadFile file) async {}

  @override
  Future<void> deleteShowcasePhoto(String photoId) async {}

  @override
  Future<void> uploadKycDocument({
    required KycDocumentType type,
    required PickedUploadFile file,
  }) async {}

  @override
  Future<void> deleteKycDocument(String documentId) async {}

  @override
  Future<TailorProfile> submitKyc() async {
    if (submitKycValidationError != null) {
      throw submitKycValidationError!;
    }
    profile = TailorProfile(
      tailorId: profile!.tailorId,
      userId: profile!.userId,
      businessName: profile!.businessName,
      address: profile!.address,
      latitude: profile!.latitude,
      longitude: profile!.longitude,
      priceBand: profile!.priceBand,
      leadTimeDays: profile!.leadTimeDays,
      socialHandles: profile!.socialHandles,
      status: VerificationStatus.pending,
      photos: profile!.photos,
      kycDocuments: profile!.kycDocuments,
      missingKycDocuments: const [],
      submittedAtUtc: DateTime.utc(2026, 12, 10, 12, 0),
    );
    return profile!;
  }

  @override
  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async {
    final list = design != null ? [design!] : <TailorDesign>[];
    return TailorDesignPage(
      items: list,
      page: page,
      pageSize: pageSize,
      total: list.length,
    );
  }

  @override
  Future<TailorDesign> getMyDesign(String designId) async => design!;

  @override
  Future<TailorDesign> createDesign(SaveDesignInput input) async {
    lastSavedDesignInput = input;
    design = TailorDesign(
      designId: 'd-new',
      tailorId: 't-1',
      title: input.title,
      description: input.description,
      category: input.category,
      priceMinor: input.priceMinor,
      currency: 'NGN',
      turnaroundDays: input.turnaroundDays,
      isAvailable: input.isAvailable,
      status: DesignStatus.draft,
      photos: const [MediaPhoto(photoId: 'dp-1')],
      completedOrders: 0,
      ratingCount: 0,
      createdAtUtc: DateTime.utc(2026, 12, 10),
      updatedAtUtc: DateTime.utc(2026, 12, 10),
    );
    return design!;
  }

  @override
  Future<TailorDesign> updateDesign(
    String designId,
    SaveDesignInput input,
  ) async {
    lastSavedDesignInput = input;
    return design!;
  }

  @override
  Future<void> archiveDesign(String designId) async {}

  @override
  Future<void> uploadDesignPhoto({
    required String designId,
    required PickedUploadFile file,
  }) async {}

  @override
  Future<void> deleteDesignPhoto({
    required String designId,
    required String photoId,
  }) async {
    deleteDesignPhotoCalls++;
    final current = design!;
    final remaining =
        current.photos.where((p) => p.photoId != photoId).toList();
    design = TailorDesign(
      designId: current.designId,
      tailorId: current.tailorId,
      title: current.title,
      description: current.description,
      category: current.category,
      priceMinor: current.priceMinor,
      currency: current.currency,
      turnaroundDays: current.turnaroundDays,
      isAvailable: current.isAvailable,
      status: remaining.isEmpty ? DesignStatus.draft : current.status,
      photos: remaining,
      completedOrders: current.completedOrders,
      averageRating: current.averageRating,
      ratingCount: current.ratingCount,
      createdAtUtc: current.createdAtUtc,
      updatedAtUtc: current.updatedAtUtc,
      videoUrl: current.videoUrl,
    );
  }

  @override
  Future<void> uploadDesignVideo({
    required String designId,
    required PickedUploadFile file,
  }) async {
    uploadDesignVideoCalls++;
    final current = design!;
    design = TailorDesign(
      designId: current.designId,
      tailorId: current.tailorId,
      title: current.title,
      description: current.description,
      category: current.category,
      priceMinor: current.priceMinor,
      currency: current.currency,
      turnaroundDays: current.turnaroundDays,
      isAvailable: current.isAvailable,
      status: current.status,
      photos: current.photos,
      videoUrl: 'https://r2.example/designs/$designId/video.mp4',
      completedOrders: current.completedOrders,
      averageRating: current.averageRating,
      ratingCount: current.ratingCount,
      createdAtUtc: current.createdAtUtc,
      updatedAtUtc: current.updatedAtUtc,
    );
  }

  @override
  Future<void> deleteDesignVideo(String designId) async {
    deleteDesignVideoCalls++;
    final current = design!;
    design = TailorDesign(
      designId: current.designId,
      tailorId: current.tailorId,
      title: current.title,
      description: current.description,
      category: current.category,
      priceMinor: current.priceMinor,
      currency: current.currency,
      turnaroundDays: current.turnaroundDays,
      isAvailable: current.isAvailable,
      status: current.status,
      photos: current.photos,
      videoUrl: null,
      completedOrders: current.completedOrders,
      averageRating: current.averageRating,
      ratingCount: current.ratingCount,
      createdAtUtc: current.createdAtUtc,
      updatedAtUtc: current.updatedAtUtc,
    );
  }

  @override
  Future<TailorDesign> publishDesign(String designId) async {
    publishCalls++;
    final current = design!;
    design = TailorDesign(
      designId: current.designId,
      tailorId: current.tailorId,
      title: current.title,
      description: current.description,
      category: current.category,
      priceMinor: current.priceMinor,
      currency: current.currency,
      turnaroundDays: current.turnaroundDays,
      isAvailable: current.isAvailable,
      status: DesignStatus.published,
      photos: current.photos,
      completedOrders: current.completedOrders,
      averageRating: current.averageRating,
      ratingCount: current.ratingCount,
      createdAtUtc: current.createdAtUtc,
      updatedAtUtc: current.updatedAtUtc,
    );
    return design!;
  }

  @override
  Future<TailorDesign> unpublishDesign(String designId) async => design!;
}

class _FakeLocationService implements ShopLocationService {
  @override
  Future<ShopCoordinates> getCurrentLocation() async =>
      const ShopCoordinates(latitude: 51.5072, longitude: -0.1276);
}

class _FakePickerService implements StudioFilePickerService {
  @override
  Future<PickedUploadFile?> pickImage({
    required bool fromCamera,
    bool allowWebp = true,
  }) async =>
      PickedUploadFile(
        bytes: Uint8List.fromList([1, 2, 3]),
        contentType: 'image/jpeg',
        fileName: 'sample.jpg',
      );

  @override
  Future<PickedUploadFile?> pickVideo({
    required bool fromCamera,
  }) async =>
      PickedUploadFile(
        bytes: Uint8List.fromList([0, 0, 0, 24]),
        contentType: 'video/mp4',
        fileName: 'showcase.mp4',
      );

  @override
  Future<PickedUploadFile?> pickKycPdf() async => PickedUploadFile(
        bytes: Uint8List.fromList([1, 2, 3]),
        contentType: 'application/pdf',
        fileName: 'id.pdf',
      );
}

TailorProfile _makeProfile({
  VerificationStatus status = VerificationStatus.draft,
  List<KycDocumentType> missing = const [],
  String? rejectionReason,
  SocialHandles socialHandles = SocialHandles.empty,
}) {
  return TailorProfile(
    tailorId: 't-1',
    userId: 'u-1',
    businessName: 'Atelier Ade',
    bio: 'Bespoke atelier',
    address: const TailorAddress(
      line: '12 Broad Street',
      city: 'Abuja',
      region: 'FCT',
      countryCode: 'NG',
    ),
    latitude: 9.05785,
    longitude: 7.49508,
    priceBand: PriceBand.standard,
    leadTimeDays: 7,
    socialHandles: socialHandles,
    status: status,
    rejectionReason: rejectionReason,
    photos: const [],
    kycDocuments: const [],
    missingKycDocuments: missing,
    submittedAtUtc: status == VerificationStatus.pending
        ? DateTime.utc(2026, 12, 10, 9, 30)
        : null,
  );
}

Widget _wrap(Widget child, _FakeTailorStudioRepository repo) {
  return ProviderScope(
    overrides: [
      tailorStudioRepositoryProvider.overrideWithValue(repo),
      shopLocationServiceProvider.overrideWithValue(_FakeLocationService()),
      studioFilePickerServiceProvider.overrideWithValue(_FakePickerService()),
    ],
    child: MaterialApp(
      theme: AppTheme.light,
      home: child,
    ),
  );
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  Future<void> scrollToAndTap(WidgetTester tester, Finder finder) async {
    await tester.scrollUntilVisible(
      finder,
      250,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.pumpAndSettle();
    await tester.tap(finder);
    await tester.pumpAndSettle();
  }

  testWidgets('TailorProfileFormPage validates required fields and uses GPS',
      (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final repo = _FakeTailorStudioRepository();

    await tester.pumpWidget(_wrap(const TailorProfileFormPage(), repo));
    await tester.pumpAndSettle();

    await scrollToAndTap(tester, find.byKey(const Key('save_profile_button')));

    expect(find.text('Business name is required.'), findsOneWidget);
    expect(find.text('Street address is required.'), findsOneWidget);

    await scrollToAndTap(
      tester,
      find.byKey(const Key('use_current_location_button')),
    );
    expect(find.text('51.5072'), findsOneWidget);
    expect(find.text('-0.1276'), findsOneWidget);
  });

  testWidgets('TailorProfileFormPage preserves loaded social handles on save',
      (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final existing = _makeProfile(
      socialHandles: const SocialHandles(
        instagram: 'atelier_ade',
        tikTok: 'atelier_tt',
      ),
    );
    final repo = _FakeTailorStudioRepository(profile: existing);

    await tester.pumpWidget(
      _wrap(TailorProfileFormPage(existingProfile: existing), repo),
    );
    await tester.pumpAndSettle();

    await scrollToAndTap(tester, find.byKey(const Key('save_profile_button')));

    expect(repo.lastSavedProfileInput?.socialHandles.instagram, 'atelier_ade');
    expect(repo.lastSavedProfileInput?.socialHandles.tikTok, 'atelier_tt');
  });

  testWidgets(
      'TailorKycPage shows checklist from missingKycDocuments and handles 400 submit error',
      (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final missingRepo = _FakeTailorStudioRepository(
      profile: _makeProfile(
        status: VerificationStatus.draft,
        missing: const [KycDocumentType.portfolio],
      ),
    );

    await tester.pumpWidget(_wrap(const TailorKycPage(), missingRepo));
    await tester.pumpAndSettle();

    expect(find.text('Submission Checklist'), findsOneWidget);
    expect(find.text('Required'), findsOneWidget);
    expect(find.text('Uploaded'), findsOneWidget);

    final disabledBtn = tester.widget<ElevatedButton>(
      find.byKey(const Key('submit_kyc_button')),
    );
    expect(disabledBtn.onPressed, isNull);

    // Now when missingKycDocuments is empty, submit is enabled and surfaces 400 server message
    final readyRepo = _FakeTailorStudioRepository(
      profile: _makeProfile(
        status: VerificationStatus.draft,
        missing: const [],
      ),
    )..submitKycValidationError = const ValidationFailure(
        'A Portfolio upload never finished. Please re-upload it.',
      );

    await tester.pumpWidget(_wrap(const TailorKycPage(), readyRepo));
    await tester.pumpAndSettle();

    await scrollToAndTap(tester, find.byKey(const Key('submit_kyc_button')));

    expect(
      find.text('A Portfolio upload never finished. Please re-upload it.'),
      findsOneWidget,
    );
  });

  testWidgets(
      'VerificationStatusBanner shows Rejected reason prominently with Fix and resubmit',
      (tester) async {
    var tapped = false;
    final rejected = _makeProfile(
      status: VerificationStatus.rejected,
      rejectionReason: 'Government ID photo is cropped and unreadable.',
    );

    await tester.pumpWidget(
      MaterialApp(
        theme: AppTheme.light,
        home: Scaffold(
          body: VerificationStatusBanner(
            profile: rejected,
            onOpenKyc: () => tapped = true,
          ),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(
      find.text('Government ID photo is cropped and unreadable.'),
      findsOneWidget,
    );
    expect(find.text('Fix and resubmit'), findsOneWidget);

    await tester.tap(find.byKey(const Key('verification_banner_action')));
    expect(tapped, isTrue);
  });

  testWidgets(
      'TailorDesignFormPage creates design in kobo, publishes, and warns on last photo removal',
      (tester) async {
    tester.view.physicalSize = const Size(1080, 2400);
    tester.view.devicePixelRatio = 1.0;
    addTearDown(tester.view.resetPhysicalSize);
    addTearDown(tester.view.resetDevicePixelRatio);

    final repo = _FakeTailorStudioRepository();

    await tester.pumpWidget(_wrap(const TailorDesignFormPage(), repo));
    await tester.pumpAndSettle();

    await tester.enterText(
      find.byKey(const Key('design_title_field')),
      'Silk Skirt & Blouse',
    );
    await tester.enterText(
      find.byKey(const Key('design_price_field')),
      '45000',
    );

    // Select Skirt & Blouse label (never raw enum name)
    await tester.tap(find.byKey(const Key('design_category_dropdown')));
    await tester.pumpAndSettle();
    expect(find.text('Skirt & Blouse'), findsWidgets);
    expect(find.text('SkirtAndBlouse'), findsNothing);
    await tester.tap(find.text('Skirt & Blouse').last);
    await tester.pumpAndSettle();

    await scrollToAndTap(tester, find.byKey(const Key('save_design_button')));

    expect(repo.lastSavedDesignInput?.category, DesignCategory.skirtAndBlouse);
    expect(repo.lastSavedDesignInput?.priceMinor, 4500000);

    // Publish the design
    await scrollToAndTap(
      tester,
      find.byKey(const Key('design_publish_action_button')),
    );
    expect(repo.publishCalls, 1);
    expect(find.text('Hide Design'), findsOneWidget);

    // Removing the last photo on a Published design shows the Draft warning first
    await scrollToAndTap(
      tester,
      find.byKey(const Key('delete_design_photo_dp-1')),
    );

    expect(find.text('Move design back to Draft?'), findsOneWidget);
    expect(
      find.textContaining('moves this Published design back to Draft'),
      findsOneWidget,
    );

    await tester.tap(find.text('Remove & Move to Draft'));
    await tester.pumpAndSettle();

    expect(repo.deleteDesignPhotoCalls, 1);
    expect(find.text('Publish Design'), findsOneWidget);
    expect(find.text('Photos (0/4)'), findsOneWidget);

    // Optional showcase video upload & remove
    await scrollToAndTap(
      tester,
      find.byKey(const Key('upload_design_video_button')),
    );
    await tester.tap(find.text('Choose video from gallery'));
    await tester.pumpAndSettle();

    expect(repo.uploadDesignVideoCalls, 1);
    expect(find.text('Showcase Video (1/1)'), findsOneWidget);
    expect(find.byKey(const Key('design_video_attached_card')), findsOneWidget);

    await scrollToAndTap(
      tester,
      find.byKey(const Key('delete_design_video_btn')),
    );
    await tester.tap(find.text('Remove Video'));
    await tester.pumpAndSettle();

    expect(repo.deleteDesignVideoCalls, 1);
    expect(find.text('Showcase Video (0/1)'), findsOneWidget);
  });
}
