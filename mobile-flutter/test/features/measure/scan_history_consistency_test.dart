import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/domain/services/scan_photo_capture_service.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/measurement_history_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/measure/presentation/widgets/scan_consistency_widgets.dart';
import 'package:tailorfit_mobile/shared/themes/app_colors.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _FakeMeasurementRepo implements MeasurementRepository {
  final MeasurementSet set;
  final Map<int, MeasurementVersion> versionsByNumber;

  _FakeMeasurementRepo({
    required this.set,
    required this.versionsByNumber,
  });

  @override
  Future<MeasurementSet> getSet(String setId) async => set;

  @override
  Future<MeasurementVersion> getVersion({
    required String setId,
    required int number,
  }) async {
    return versionsByNumber[number]!;
  }

  @override
  Future<List<MeasurementSetSummary>> getSets() async => const [];

  @override
  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  }) =>
      throw UnimplementedError();

  @override
  Future<MeasurementSet> updateSet({
    required String setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  }) =>
      throw UnimplementedError();

  @override
  Future<MeasurementVersion> addVersion({
    required String setId,
    required MeasurementValues values,
    String? notes,
  }) =>
      throw UnimplementedError();

  @override
  Future<MeasurementReminder> getReminder() => throw UnimplementedError();

  @override
  Future<MeasurementReminder> setReminderEnabled(bool enabled) =>
      throw UnimplementedError();
}

class _FakeScanRepo implements ScanRepository {
  final List<ScanResult> scans;
  final Object? listError;
  int getMyScansCalls = 0;
  int getScanCalls = 0;

  _FakeScanRepo({this.scans = const [], this.listError});

  @override
  Future<List<ScanResult>> getMyScans() async {
    getMyScansCalls++;
    if (listError != null) throw listError!;
    return scans;
  }

  @override
  Future<ScanResult> getScan(String scanId) async {
    getScanCalls++;
    throw AssertionError('History must never call GET /api/scans/{scanId}.');
  }

  @override
  Future<List<UserConsent>> getActiveConsents() => throw UnimplementedError();

  @override
  Future<bool> hasCurrentBodyScanConsent() => throw UnimplementedError();

  @override
  Future<UserConsent> grantBodyScanConsent() => throw UnimplementedError();

  @override
  Future<void> withdrawBodyScanConsent() => throw UnimplementedError();

  @override
  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> uploadScanPhotosAndCleanUp({
    required String frontUploadUrl,
    required String sideUploadUrl,
    required CapturedScanPhoto frontPhoto,
    required CapturedScanPhoto sidePhoto,
  }) =>
      throw UnimplementedError();

  @override
  Future<void> dispatchScan(String scanId) => throw UnimplementedError();

  @override
  Future<ScanDataDeleted> deleteMyScanData() => throw UnimplementedError();
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  final baseTime = DateTime.utc(2026, 12, 19, 10);
  const sampleValues = MeasurementValues(
    chestCm: 98,
    waistCm: 84,
    hipsCm: 100,
    heightCm: 175,
  );

  MeasurementVersion makeVersion({
    required int number,
    required MeasurementSource source,
    String setId = 'SET-SELF',
    String? scanId,
  }) {
    return MeasurementVersion(
      versionId: 'VER-$number',
      setId: setId,
      number: number,
      source: source,
      isEstimate: source == MeasurementSource.scan,
      values: sampleValues,
      scanId: scanId,
      createdAtUtc: baseTime.add(Duration(days: number)),
    );
  }

  MeasurementSet buildFixtureSet() {
    final current = makeVersion(
      number: 4,
      source: MeasurementSource.scan,
      scanId: 'SCN-LOW',
    );
    return MeasurementSet(
      setId: 'SET-SELF',
      name: 'My measurements',
      relationship: MeasurementRelationship.self,
      current: current,
      versions: [
        MeasurementVersionSummary(
          versionId: 'VER-4',
          number: 4,
          source: MeasurementSource.scan,
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 4)),
        ),
        MeasurementVersionSummary(
          versionId: 'VER-3',
          number: 3,
          source: MeasurementSource.scan,
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 3)),
        ),
        MeasurementVersionSummary(
          versionId: 'VER-2',
          number: 2,
          source: MeasurementSource.manual,
          isEstimate: false,
          createdAtUtc: baseTime.add(const Duration(days: 2)),
        ),
        MeasurementVersionSummary(
          versionId: 'VER-1',
          number: 1,
          source: MeasurementSource.scan,
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 1)),
        ),
      ],
      createdAtUtc: baseTime,
      updatedAtUtc: baseTime.add(const Duration(days: 4)),
    );
  }

  Map<int, MeasurementVersion> buildFixtureVersions() => {
        4: makeVersion(
          number: 4,
          source: MeasurementSource.scan,
          scanId: 'SCN-LOW',
        ),
        3: makeVersion(
          number: 3,
          source: MeasurementSource.scan,
          scanId: 'SCN-GOOD',
        ),
        2: makeVersion(
          number: 2,
          source: MeasurementSource.manual,
        ),
        1: makeVersion(
          number: 1,
          source: MeasurementSource.scan,
          scanId: 'SCN-FIRST',
        ),
      };

  List<ScanResult> buildFixtureScans() => [
        ScanResult(
          scanId: 'SCN-LOW',
          status: 'Completed',
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 4)),
          consistencyScore: 48,
          retakeRecommended: true,
          retakeReasons: const [
            'Waist came out 15% larger than your earlier scan.',
          ],
        ),
        ScanResult(
          scanId: 'SCN-GOOD',
          status: 'Completed',
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 3)),
          consistencyScore: 86,
          retakeRecommended: false,
          retakeReasons: const [],
        ),
        ScanResult(
          scanId: 'SCN-FIRST',
          status: 'Completed',
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 1)),
          consistencyScore: null,
          retakeRecommended: false,
          retakeReasons: const [],
        ),
        // Scan belonging to a different family profile set — must never appear here.
        ScanResult(
          scanId: 'SCN-OTHER-FAMILY',
          status: 'Completed',
          isEstimate: true,
          createdAtUtc: baseTime.add(const Duration(days: 5)),
          consistencyScore: 99,
          retakeRecommended: false,
          retakeReasons: const [],
        ),
      ];

  Widget buildApp({
    required _FakeMeasurementRepo measurementRepo,
    required _FakeScanRepo scanRepo,
    void Function(MeasurementSetSummary? extra)? onQuickScanOpened,
  }) {
    final router = GoRouter(
      initialLocation: '/history',
      routes: [
        GoRoute(
          path: '/history',
          builder: (_, __) => const MeasurementHistoryPage(setId: 'SET-SELF'),
        ),
        GoRoute(
          path: '/customer/measure/scan',
          builder: (_, state) {
            final extra = state.extra is MeasurementSetSummary
                ? state.extra as MeasurementSetSummary
                : null;
            onQuickScanOpened?.call(extra);
            return Scaffold(
              body: Text('QuickScan:${extra?.setId ?? 'none'}'),
            );
          },
        ),
      ],
    );

    return ProviderScope(
      overrides: [
        measurementRepositoryProvider.overrideWithValue(measurementRepo),
        scanRepositoryProvider.overrideWithValue(scanRepo),
      ],
      child: MaterialApp.router(
        theme: AppTheme.light,
        routerConfig: router,
      ),
    );
  }

  testWidgets(
      'history shows score chips (good/warning), First scan, nothing for manual, and calls getMyScans once',
      (tester) async {
    final measurementRepo = _FakeMeasurementRepo(
      set: buildFixtureSet(),
      versionsByNumber: buildFixtureVersions(),
    );
    final scanRepo = _FakeScanRepo(scans: buildFixtureScans());

    await tester.pumpWidget(
      buildApp(measurementRepo: measurementRepo, scanRepo: scanRepo),
    );
    await tester.pumpAndSettle();

    expect(scanRepo.getMyScansCalls, 1);
    expect(scanRepo.getScanCalls, 0);

    // Good score (>= 70) chip uses success colour.
    expect(find.text('Consistency 86/100'), findsOneWidget);
    final goodText = tester.widget<Text>(find.text('Consistency 86/100'));
    expect(goodText.style?.color, AppColors.success);

    // Low score (< 70) chip uses warning/error colour.
    expect(find.text('Consistency 48/100'), findsOneWidget);
    final lowText = tester.widget<Text>(find.text('Consistency 48/100'));
    expect(lowText.style?.color, AppColors.error);

    // Null score shows "First scan".
    expect(find.text('First scan'), findsOneWidget);

    // Other family member's scan is never shown.
    expect(find.text('Consistency 99/100'), findsNothing);

    // Exactly 3 consistency chips (for the 3 scan versions; none for Manual v2).
    expect(find.byType(ScanConsistencyChip), findsNWidgets(3));
    expect(find.text('Version 2'), findsOneWidget);
  });

  testWidgets(
      'detail sheet shows retake reasons and Retake scan button opening Quick Scan for the same set',
      (tester) async {
    MeasurementSetSummary? receivedTargetSet;
    final measurementRepo = _FakeMeasurementRepo(
      set: buildFixtureSet(),
      versionsByNumber: buildFixtureVersions(),
    );
    final scanRepo = _FakeScanRepo(scans: buildFixtureScans());

    await tester.pumpWidget(
      buildApp(
        measurementRepo: measurementRepo,
        scanRepo: scanRepo,
        onQuickScanOpened: (extra) => receivedTargetSet = extra,
      ),
    );
    await tester.pumpAndSettle();

    // Open Version 4 (retakeRecommended: true).
    await tester.tap(find.text('Version 4'));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('scan-retake-card')), findsOneWidget);
    expect(find.text('48/100'), findsOneWidget);
    expect(
      find.text('Waist came out 15% larger than your earlier scan.'),
      findsOneWidget,
    );
    expect(find.byKey(const Key('history-retake-scan-button')), findsOneWidget);

    await tester.tap(find.byKey(const Key('history-retake-scan-button')));
    await tester.pumpAndSettle();

    expect(receivedTargetSet?.setId, 'SET-SELF');
    expect(find.text('QuickScan:SET-SELF'), findsOneWidget);
    expect(scanRepo.getScanCalls, 0);
  });

  testWidgets('detail sheet shows ScanConsistencyNote when score is 70 or above',
      (tester) async {
    final measurementRepo = _FakeMeasurementRepo(
      set: buildFixtureSet(),
      versionsByNumber: buildFixtureVersions(),
    );
    final scanRepo = _FakeScanRepo(scans: buildFixtureScans());

    await tester.pumpWidget(
      buildApp(measurementRepo: measurementRepo, scanRepo: scanRepo),
    );
    await tester.pumpAndSettle();

    await tester.tap(find.text('Version 3'));
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('scan-consistency-note')), findsOneWidget);
    expect(
      find.text('Consistency 86/100: this scan matches your earlier scans.'),
      findsOneWidget,
    );
    expect(find.byKey(const Key('history-retake-scan-button')), findsNothing);
  });

  testWidgets('failed scans request still renders the measurement history cleanly',
      (tester) async {
    final measurementRepo = _FakeMeasurementRepo(
      set: buildFixtureSet(),
      versionsByNumber: buildFixtureVersions(),
    );
    final scanRepo = _FakeScanRepo(
      listError: const NetworkFailure('Offline'),
    );

    await tester.pumpWidget(
      buildApp(measurementRepo: measurementRepo, scanRepo: scanRepo),
    );
    await tester.pumpAndSettle();

    expect(find.text('My measurements'), findsOneWidget);
    expect(find.text('Version 4'), findsOneWidget);
    expect(find.text('Version 3'), findsOneWidget);
    expect(find.text('Version 2'), findsOneWidget);
    expect(find.text('Version 1'), findsOneWidget);
    expect(find.byType(ScanConsistencyChip), findsNothing);
  });
}
