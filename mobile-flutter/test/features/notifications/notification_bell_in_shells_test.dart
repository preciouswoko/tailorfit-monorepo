import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/domain/repositories/catalogue_repository.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/state/compliance_provider.dart';
import 'package:tailorfit_mobile/features/customer/presentation/pages/customer_shell_page.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/widgets/notification_bell_button.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_shell_page.dart';
import 'package:tailorfit_mobile/features/tailor/presentation/pages/tailor_shell_page.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/repositories/tailor_studio_repository.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/state/tailor_studio_providers.dart'
    as studio;

class _EmptyTailorStudioRepository implements TailorStudioRepository {
  const _EmptyTailorStudioRepository();

  @override
  Future<TailorProfile?> getMyProfile() async => null;

  @override
  Future<TailorProfile> saveMyProfile(SaveTailorProfileInput input) =>
      throw UnimplementedError();

  @override
  Future<void> uploadShowcasePhoto(PickedUploadFile file) =>
      throw UnimplementedError();

  @override
  Future<void> deleteShowcasePhoto(String photoId) =>
      throw UnimplementedError();

  @override
  Future<void> uploadKycDocument({
    required KycDocumentType type,
    required PickedUploadFile file,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> deleteKycDocument(String documentId) =>
      throw UnimplementedError();

  @override
  Future<TailorProfile> submitKyc() => throw UnimplementedError();

  @override
  Future<TailorDesignPage> getMyDesigns({
    DesignStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const TailorDesignPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<TailorDesign> getMyDesign(String designId) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> createDesign(SaveDesignInput input) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> updateDesign(String designId, SaveDesignInput input) =>
      throw UnimplementedError();

  @override
  Future<void> archiveDesign(String designId) => throw UnimplementedError();

  @override
  Future<void> uploadDesignPhoto({
    required String designId,
    required PickedUploadFile file,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> deleteDesignPhoto({
    required String designId,
    required String photoId,
  }) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> publishDesign(String designId) =>
      throw UnimplementedError();

  @override
  Future<TailorDesign> unpublishDesign(String designId) =>
      throw UnimplementedError();
}

class _EmptyCatalogueRepository implements CatalogueRepository {
  const _EmptyCatalogueRepository();

  PagedResult<T> _empty<T>() =>
      PagedResult<T>(items: <T>[], page: 1, pageSize: 20, total: 0);

  @override
  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();

  @override
  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();

  @override
  Future<DesignDetail> getDesignDetail(String designId) =>
      throw UnimplementedError();

  @override
  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();

  @override
  Future<TailorPublicProfile> getTailorProfile(String tailorId) =>
      throw UnimplementedError();

  @override
  Future<PagedResult<DesignSummary>> getTailorDesigns(
    String tailorId, {
    int page = 1,
    int pageSize = 20,
  }) async =>
      _empty();
}

const _status = DueDiligenceStatus(
  userId: 'u-1',
  role: 'Customer',
  level: DueDiligenceLevel.none,
  missing: [],
  nextOfKin: null,
  guarantors: [],
  guarantorsRequired: 2,
  canRiderGoOnline: false,
);

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets('the customer shell shows the notification bell', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          catalogueRepositoryProvider
              .overrideWithValue(const _EmptyCatalogueRepository()),
          measurementSetsProvider
              .overrideWith((ref) async => const <MeasurementSetSummary>[]),
          myScansProvider.overrideWith((ref) async => const <ScanResult>[]),
          hasBodyScanConsentProvider.overrideWith((ref) async => true),
          dueDiligenceStatusProvider.overrideWith((ref) async => _status),
        ],
        child: const MaterialApp(home: CustomerShellPage()),
      ),
    );
    await tester.pump();
    await tester.pump();

    expect(find.byType(NotificationBellButton), findsOneWidget);
  });

  testWidgets('the tailor shell shows the notification bell', (tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          studio.tailorStudioRepositoryProvider
              .overrideWithValue(const _EmptyTailorStudioRepository()),
          studio.tailorProfileProvider.overrideWith((ref) async => null),
          dueDiligenceStatusProvider.overrideWith((ref) async => _status),
        ],
        child: const MaterialApp(home: TailorShellPage()),
      ),
    );
    await tester.pump();
    await tester.pump();

    expect(find.byType(NotificationBellButton), findsOneWidget);
  });

  testWidgets('the rider shell shows the notification bell', (tester) async {
    await tester.pumpWidget(
      const ProviderScope(child: MaterialApp(home: RiderShellPage())),
    );
    await tester.pump();

    expect(find.byType(NotificationBellButton), findsOneWidget);
  });
}
