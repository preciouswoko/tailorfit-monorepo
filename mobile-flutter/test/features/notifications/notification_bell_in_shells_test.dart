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
      const ProviderScope(child: MaterialApp(home: TailorShellPage())),
    );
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
