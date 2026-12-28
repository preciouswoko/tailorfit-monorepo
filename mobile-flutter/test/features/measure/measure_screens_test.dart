import 'dart:typed_data';

import 'package:camera/camera.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/account/presentation/state/account_provider.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/domain/services/scan_photo_capture_service.dart';
import 'package:tailorfit_mobile/features/measure/presentation/widgets/measurement_group_list.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/manual_measurement_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/measure_tab_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/measurement_history_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/quick_scan_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _FakeMeasurementRepo implements MeasurementRepository {
  List<MeasurementSetSummary> sets;
  AppFailure? error;
  MeasurementValues? lastCreatedValues;
  MeasurementValues? lastAddedVersionValues;
  MeasurementSet? detailSet;
  MeasurementVersion? detailVersion;

  _FakeMeasurementRepo({
    this.sets = const [],
    this.error,
    this.detailSet,
    this.detailVersion,
  });

  @override
  Future<List<MeasurementSetSummary>> getSets() async {
    if (error != null) throw error!;
    return sets;
  }

  @override
  Future<MeasurementSet> getSet(String setId) async {
    if (error != null) throw error!;
    return detailSet!;
  }

  Gender? lastCreatedGender;

  @override
  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  }) async {
    if (error != null) throw error!;
    lastCreatedValues = values;
    lastCreatedGender = gender;
    final now = DateTime.utc(2026, 12, 7);
    final v = MeasurementVersion(
      versionId: 'v-1',
      setId: 'set-1',
      number: 1,
      source: MeasurementSource.manual,
      isEstimate: false,
      values: values,
      notes: notes,
      createdAtUtc: now,
    );
    return MeasurementSet(
      setId: 'set-1',
      name: name ?? relationship.defaultName,
      relationship: relationship,
      current: v,
      versions: [
        MeasurementVersionSummary(
          versionId: 'v-1',
          number: 1,
          source: MeasurementSource.manual,
          isEstimate: false,
          createdAtUtc: now,
        ),
      ],
      createdAtUtc: now,
      updatedAtUtc: now,
    );
  }

  @override
  Future<MeasurementSet> updateSet({
    required String setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  }) async {
    if (error != null) throw error!;
    return detailSet!;
  }

  @override
  Future<MeasurementVersion> addVersion({
    required String setId,
    required MeasurementValues values,
    String? notes,
  }) async {
    if (error != null) throw error!;
    lastAddedVersionValues = values;
    return MeasurementVersion(
      versionId: 'v-2',
      setId: setId,
      number: 2,
      source: MeasurementSource.manual,
      isEstimate: false,
      values: values,
      notes: notes,
      createdAtUtc: DateTime.utc(2026, 12, 7),
    );
  }

  @override
  Future<MeasurementVersion> getVersion({
    required String setId,
    required int number,
  }) async {
    if (error != null) throw error!;
    return detailVersion!;
  }

  MeasurementReminder? reminder;
  bool? lastReminderEnabled;

  @override
  Future<MeasurementReminder> getReminder() async {
    if (error != null) throw error!;
    return reminder ??
        const MeasurementReminder(
          enabled: true,
          serviceEnabled: true,
          intervalDays: 180,
          isDue: false,
        );
  }

  @override
  Future<MeasurementReminder> setReminderEnabled(bool enabled) async {
    lastReminderEnabled = enabled;
    final current = await getReminder();
    reminder = MeasurementReminder(
      enabled: enabled,
      serviceEnabled: current.serviceEnabled,
      intervalDays: current.intervalDays,
      lastMeasuredAtUtc: current.lastMeasuredAtUtc,
      dueAtUtc: current.dueAtUtc,
      isDue: current.isDue,
    );
    return reminder!;
  }
}

class _FakeScanRepo implements ScanRepository {
  bool consentGranted;
  bool consentGrantCalled = false;
  bool uploadCalled = false;
  bool photosDeletedAfterUpload = false;
  bool dispatchCalled = false;
  int pollCount = 0;
  List<ScanResult> myScans;

  _FakeScanRepo({
    this.consentGranted = false,
  }) : myScans = const [];

  @override
  Future<List<UserConsent>> getActiveConsents() async => const [];

  @override
  Future<bool> hasCurrentBodyScanConsent() async => consentGranted;

  @override
  Future<UserConsent> grantBodyScanConsent() async {
    consentGrantCalled = true;
    consentGranted = true;
    return UserConsent(
      purpose: ConsentPolicies.bodyScanProcessing,
      policyVersion: ConsentPolicies.bodyScanPolicyVersion,
      grantedAtUtc: DateTime.utc(2026, 12, 7),
    );
  }

  @override
  Future<void> withdrawBodyScanConsent() async {
    consentGranted = false;
  }

  @override
  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  }) async {
    return const CreateScanUploadUrls(
      scanId: 'scan-99',
      frontUploadUrl: 'https://r2.test/front',
      sideUploadUrl: 'https://r2.test/side',
      status: 'AwaitingUpload',
    );
  }

  @override
  Future<void> uploadScanPhotosAndCleanUp({
    required String frontUploadUrl,
    required String sideUploadUrl,
    required CapturedScanPhoto frontPhoto,
    required CapturedScanPhoto sidePhoto,
  }) async {
    uploadCalled = true;
    await frontPhoto.deleteFromDevice();
    await sidePhoto.deleteFromDevice();
    photosDeletedAfterUpload = frontPhoto.isDeleted && sidePhoto.isDeleted;
  }

  @override
  Future<void> dispatchScan(String scanId) async {
    dispatchCalled = true;
  }

  @override
  Future<ScanResult> getScan(String scanId) async {
    pollCount++;
    return ScanResult(
      scanId: scanId,
      status: 'Completed',
      isEstimate: true,
      method: 'height-ratio-estimate',
      measurements: const MeasurementValues(
        chestCm: 97.1,
        waistCm: 79.6,
        hipsCm: 98.9,
        shoulderCm: 45.2,
      ),
      createdAtUtc: DateTime.utc(2026, 12, 7),
      completedAtUtc: DateTime.utc(2026, 12, 7),
    );
  }

  @override
  Future<List<ScanResult>> getMyScans() async => myScans;

  @override
  Future<ScanDataDeleted> deleteMyScanData() async {
    myScans = const [];
    return const ScanDataDeleted(deletedScans: 1, deletedPhotos: 2);
  }
}

class _FakeCaptureService implements ScanPhotoCaptureService {
  int calls = 0;

  @override
  Future<CapturedScanPhoto> capturePhoto({
    required ScanPhotoPose pose,
    CameraController? controller,
  }) async {
    calls++;
    return CapturedScanPhoto(
      pose: pose,
      bytes: Uint8List.fromList([0xFF, 0xD8, 0xFF, 0xD9]),
    );
  }
}

Widget _wrap(Widget child, List<Override> overrides) {
  return ProviderScope(
    overrides: overrides,
    child: MaterialApp(
      theme: AppTheme.light,
      home: Scaffold(body: child),
    ),
  );
}

void main() {
  testWidgets(
      'MeasureTabPage shows current measurements, estimate badge, and unit switch',
      (tester) async {
    final now = DateTime.utc(2026, 12, 7);
    final measureRepo = _FakeMeasurementRepo(
      sets: [
        MeasurementSetSummary(
          setId: 'set-1',
          name: 'My measurements',
          versionCount: 2,
          updatedAtUtc: now,
          current: MeasurementVersion(
            versionId: 'v-2',
            setId: 'set-1',
            number: 2,
            source: MeasurementSource.scan,
            isEstimate: true,
            values: const MeasurementValues(chestCm: 101.6, waistCm: 81.3),
            createdAtUtc: now,
          ),
        ),
      ],
    );
    final scanRepo = _FakeScanRepo();

    await tester.pumpWidget(
      _wrap(
        const MeasureTabPage(),
        [
          measurementRepositoryProvider.overrideWithValue(measureRepo),
          scanRepositoryProvider.overrideWithValue(scanRepo),
        ],
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Saved Profiles'), findsOneWidget);
    expect(find.text('Estimate'), findsOneWidget);
    expect(find.text('101.6 cm'), findsOneWidget);

    await tester.tap(find.text('in'));
    await tester.pumpAndSettle();

    expect(find.text('40 in'), findsOneWidget);
  });

  testWidgets('MeasureTabPage shows offline error state on NetworkFailure',
      (tester) async {
    final measureRepo = _FakeMeasurementRepo(
      error: const NetworkFailure('No internet connection.'),
    );

    await tester.pumpWidget(
      _wrap(
        const MeasureTabPage(),
        [
          measurementRepositoryProvider.overrideWithValue(measureRepo),
          scanRepositoryProvider.overrideWithValue(_FakeScanRepo()),
        ],
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('You appear to be offline'), findsOneWidget);
    expect(find.text('No internet connection.'), findsOneWidget);
  });

  testWidgets(
      'ManualMeasurementPage converts inches to cm and shows field guide',
      (tester) async {
    final measureRepo = _FakeMeasurementRepo();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          measurementRepositoryProvider.overrideWithValue(measureRepo),
          // The customer's own profile starts with their account's gender.
          accountGenderProvider.overrideWithValue(Gender.male),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const ManualMeasurementPage(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    await tester.scrollUntilVisible(
      find.byKey(const Key('guide_neckCm')),
      100,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.pumpAndSettle();

    // Open how-to-measure guide for Neck.
    await tester.tap(find.byKey(const Key('guide_neckCm')));
    await tester.pumpAndSettle();
    expect(find.text('How to measure: Neck'), findsOneWidget);
    await tester.tap(find.byTooltip('Close guide'));
    await tester.pumpAndSettle();

    // Switch to inches, enter 40 inches for chest -> should send 101.6 cm to API.
    await tester.tap(find.text('in'));
    await tester.pumpAndSettle();

    await tester.enterText(
        find.byKey(const Key('measure_field_chestCm')), '40');
    await tester.scrollUntilVisible(
      find.byKey(const Key('save_manual_measurements_button')),
      300,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.tap(find.byKey(const Key('save_manual_measurements_button')));
    await tester.pumpAndSettle();

    expect(measureRepo.lastCreatedValues?.chestCm, 101.6);
    expect(measureRepo.lastCreatedGender, Gender.male);
  });

  group('Measurements for each garment', () {
    Future<_FakeMeasurementRepo> openForm(
      WidgetTester tester, {
      required Gender gender,
    }) async {
      tester.view.physicalSize = const Size(1200, 12000);
      tester.view.devicePixelRatio = 1;
      addTearDown(tester.view.reset);
      final repo = _FakeMeasurementRepo();
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider.overrideWithValue(repo),
            accountGenderProvider.overrideWithValue(gender),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const ManualMeasurementPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();
      return repo;
    }

    Finder field(String key) => find.byKey(Key('measure_field_$key'));

    testWidgets('picking agbada shows its fields and saves hidden ones too',
        (tester) async {
      final repo = await openForm(tester, gender: Gender.male);
      expect(field('underbustCm'), findsNothing);
      await tester.enterText(field('calfCm'), '38');
      await tester.enterText(field('forearmCm'), '28');

      await tester.tap(find.byKey(const Key('garment_chip_agbada')));
      await tester.pumpAndSettle();
      expect(field('agbadaLengthCm'), findsOneWidget);
      expect(field('headCm'), findsOneWidget);
      expect(field('forearmCm'), findsNothing);
      await tester.enterText(field('agbadaLengthCm'), '117');
      await tester
          .tap(find.byKey(const Key('save_manual_measurements_button')));
      await tester.pumpAndSettle();

      expect(repo.lastCreatedValues?.agbadaLengthCm, 117);
      expect(repo.lastCreatedValues?.calfCm, 38);
      expect(repo.lastCreatedValues?.forearmCm, 28);
    });

    testWidgets('a mistake in a hidden field brings every field back',
        (tester) async {
      final repo = await openForm(tester, gender: Gender.female);
      await tester.enterText(field('underbustCm'), '9999');
      await tester.tap(find.byKey(const Key('garment_chip_trousers')));
      await tester.pumpAndSettle();
      expect(field('underbustCm'), findsNothing);

      await tester
          .tap(find.byKey(const Key('save_manual_measurements_button')));
      await tester.pumpAndSettle();

      expect(field('underbustCm'), findsOneWidget);
      expect(find.textContaining('Must be between'), findsOneWidget);
      expect(repo.lastCreatedValues, isNull);
    });

    testWidgets('a scan estimate says which numbers to check', (tester) async {
      Future<void> show(Gender gender) => tester.pumpWidget(
            _wrap(
              MeasurementGroupList(
                values: const MeasurementValues(
                  chestCm: 96,
                  bustSpanCm: 19,
                  armholeCm: 43,
                  agbadaLengthCm: 120,
                ),
                unit: MeasurementUnit.cm,
                isEstimate: true,
                gender: gender,
              ),
              const [],
            ),
          );

      await show(Gender.male);
      expect(find.text('Bust Span'), findsNothing);
      expect(find.text('Worked out, check with a tape'), findsOneWidget);
      expect(find.text('Suggested size, change to taste'), findsOneWidget);
      expect(find.text('Lower Body'), findsNothing);

      await show(Gender.female);
      expect(find.text('Bust Span'), findsOneWidget);
    });
  });

  testWidgets(
      'MeasurementHistoryPage renders versions and opens version details',
      (tester) async {
    final now = DateTime.utc(2026, 12, 7);
    final v2 = MeasurementVersion(
      versionId: 'v-2',
      setId: 'set-1',
      number: 2,
      source: MeasurementSource.manual,
      isEstimate: false,
      values: const MeasurementValues(chestCm: 102.0),
      createdAtUtc: now,
    );
    final measureRepo = _FakeMeasurementRepo(
      detailSet: MeasurementSet(
        setId: 'set-1',
        name: 'My measurements',
        current: v2,
        versions: [
          MeasurementVersionSummary(
            versionId: 'v-2',
            number: 2,
            source: MeasurementSource.manual,
            isEstimate: false,
            createdAtUtc: now,
          ),
          MeasurementVersionSummary(
            versionId: 'v-1',
            number: 1,
            source: MeasurementSource.scan,
            isEstimate: true,
            createdAtUtc: now.subtract(const Duration(days: 1)),
          ),
        ],
        createdAtUtc: now,
        updatedAtUtc: now,
      ),
      detailVersion: MeasurementVersion(
        versionId: 'v-1',
        setId: 'set-1',
        number: 1,
        source: MeasurementSource.scan,
        isEstimate: true,
        values: const MeasurementValues(chestCm: 99.5),
        createdAtUtc: now.subtract(const Duration(days: 1)),
      ),
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          measurementRepositoryProvider.overrideWithValue(measureRepo),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const MeasurementHistoryPage(setId: 'set-1'),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Version 2'), findsOneWidget);
    expect(find.text('Version 1'), findsOneWidget);

    await tester.tap(find.text('Version 1'));
    await tester.pumpAndSettle();

    expect(find.text('99.5 cm'), findsOneWidget);
  });

  testWidgets(
      'QuickScanPage asks consent, captures photos, uploads, deletes, and shows estimate result',
      (tester) async {
    final scanRepo = _FakeScanRepo(consentGranted: false);

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          scanRepositoryProvider.overrideWithValue(scanRepo),
          scanPhotoCaptureServiceProvider.overrideWithValue(
            _FakeCaptureService(),
          ),
          scanPollIntervalProvider.overrideWithValue(
            const Duration(milliseconds: 10),
          ),
          scanMaxPollAttemptsProvider.overrideWithValue(5),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const QuickScanPage(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    // Step 1: NDPA Consent gate shown first.
    expect(find.text('Quick Scan Photo Consent'), findsOneWidget);
    await tester.scrollUntilVisible(
      find.text('I Consent to Quick Scan'),
      300,
      scrollable: find.byType(Scrollable).first,
    );
    await tester.tap(find.text('I Consent to Quick Scan'));
    await tester.pumpAndSettle();
    expect(scanRepo.consentGrantCalled, isTrue);

    // Step 2: Enter height and capture front + side photos.
    await tester.enterText(find.byKey(const Key('scan_height_field')), '175');
    await tester.pumpAndSettle();
    await tester.ensureVisible(
      find.byKey(const Key('capture_front_photo_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('capture_front_photo_button')));
    await tester.pumpAndSettle();
    await tester.ensureVisible(
      find.byKey(const Key('capture_side_photo_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('capture_side_photo_button')));
    await tester.pumpAndSettle();

    // Step 3: Upload, dispatch, poll -> shows Estimate result (never calls it 3D scan).
    await tester.ensureVisible(
      find.byKey(const Key('submit_quick_scan_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('submit_quick_scan_button')));
    await tester.pumpAndSettle();

    expect(scanRepo.uploadCalled, isTrue);
    expect(scanRepo.photosDeletedAfterUpload, isTrue);
    expect(scanRepo.dispatchCalled, isTrue);
    expect(find.text('Quick Scan Estimate Ready'), findsOneWidget);
    expect(find.text('Estimate Only'), findsOneWidget);
    expect(find.byKey(const Key('measurement_body_report_card')), findsOneWidget);
    expect(find.text('97.1 cm'), findsAtLeastNWidgets(1));
    expect(find.textContaining('3D'), findsNothing);
  });

  testWidgets(
      'QuickScanPage self-timer delays capture so a full-body photo can be taken alone',
      (tester) async {
    final capture = _FakeCaptureService();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          scanRepositoryProvider.overrideWithValue(
            _FakeScanRepo(consentGranted: true),
          ),
          scanPhotoCaptureServiceProvider.overrideWithValue(capture),
          scanPollIntervalProvider.overrideWithValue(
            const Duration(milliseconds: 10),
          ),
          scanMaxPollAttemptsProvider.overrideWithValue(5),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const QuickScanPage(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('self_timer_0s')), findsOneWidget);
    expect(find.byKey(const Key('self_timer_3s')), findsOneWidget);
    expect(find.byKey(const Key('self_timer_10s')), findsOneWidget);

    await tester.enterText(find.byKey(const Key('scan_height_field')), '175');
    await tester.pumpAndSettle();
    await tester.ensureVisible(find.byKey(const Key('self_timer_3s')));
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('self_timer_3s')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(
      find.byKey(const Key('capture_front_photo_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('capture_front_photo_button')));
    await tester.pump();

    // Still counting down, so no picture has been taken yet.
    expect(capture.calls, 0);

    await tester.pump(const Duration(seconds: 1));
    expect(capture.calls, 0);
    await tester.pump(const Duration(seconds: 1));
    expect(capture.calls, 0);
    await tester.pump(const Duration(seconds: 1));
    await tester.pumpAndSettle();

    expect(capture.calls, 1);
  });

  group('MeasurementReminderCard', () {
    MeasurementSetSummary oneSet(DateTime updated) => MeasurementSetSummary(
          setId: 'set-1',
          name: 'My measurements',
          versionCount: 1,
          updatedAtUtc: updated,
          current: MeasurementVersion(
            versionId: 'v-1',
            setId: 'set-1',
            number: 1,
            source: MeasurementSource.manual,
            isEstimate: false,
            values: const MeasurementValues(chestCm: 96),
            createdAtUtc: updated,
          ),
        );

    testWidgets('shows the due date and turns reminders off', (tester) async {
      final measured = DateTime.utc(2026, 12, 1, 12);
      final repo = _FakeMeasurementRepo(sets: [oneSet(measured)])
        ..reminder = MeasurementReminder(
          enabled: true,
          serviceEnabled: true,
          intervalDays: 180,
          lastMeasuredAtUtc: measured,
          dueAtUtc: measured.add(const Duration(days: 180)),
          isDue: false,
        );

      await tester.pumpWidget(
        _wrap(
          const MeasureTabPage(),
          [
            measurementRepositoryProvider.overrideWithValue(repo),
            scanRepositoryProvider.overrideWithValue(_FakeScanRepo()),
          ],
        ),
      );
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.text('Retake reminder'), 200,
          scrollable: find.byType(Scrollable).first);

      expect(find.text('Retake reminder'), findsOneWidget);
      expect(find.textContaining('every 6 months'), findsOneWidget);
      expect(find.textContaining('due 30 May 2027'), findsOneWidget);

      await tester.scrollUntilVisible(find.byType(Switch), 200,
          scrollable: find.byType(Scrollable).first);
      await tester.ensureVisible(find.byType(Switch));
      await tester.pumpAndSettle();
      await tester.tap(find.byType(Switch));
      await tester.pumpAndSettle();

      expect(repo.lastReminderEnabled, isFalse);
    });

    testWidgets('nudges the customer once measurements are due',
        (tester) async {
      final measured = DateTime.utc(2026, 1, 1, 12);
      final repo = _FakeMeasurementRepo(sets: [oneSet(measured)])
        ..reminder = MeasurementReminder(
          enabled: true,
          serviceEnabled: false,
          intervalDays: 180,
          lastMeasuredAtUtc: measured,
          dueAtUtc: measured.add(const Duration(days: 180)),
          isDue: true,
        );

      await tester.pumpWidget(
        _wrap(
          const MeasureTabPage(),
          [
            measurementRepositoryProvider.overrideWithValue(repo),
            scanRepositoryProvider.overrideWithValue(_FakeScanRepo()),
          ],
        ),
      );
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(find.text('Update Measurements'), 200,
          scrollable: find.byType(Scrollable).first);

      expect(find.text('Time to update your measurements'), findsOneWidget);
      expect(find.text('Update Measurements'), findsOneWidget);
      // An admin has paused reminders, so there is no switch to show.
      expect(find.byType(Switch), findsNothing);
    });
  });

  testWidgets(
      'QuickScanPage supports feet and inches input and shows capture instructions',
      (tester) async {
    final scanRepo = _FakeScanRepo(consentGranted: true);
    final capture = _FakeCaptureService();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          scanRepositoryProvider.overrideWithValue(scanRepo),
          scanPhotoCaptureServiceProvider.overrideWithValue(capture),
          scanPollIntervalProvider.overrideWithValue(
            const Duration(milliseconds: 10),
          ),
          scanMaxPollAttemptsProvider.overrideWithValue(5),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const QuickScanPage(),
        ),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('scan_instructions_box')), findsOneWidget);
    expect(find.byKey(const Key('scan_readiness_hint')), findsOneWidget);

    // Switch to inches -> Feet + Inches fields appear.
    await tester.tap(find.text('in'));
    await tester.pumpAndSettle();

    await tester.enterText(find.byKey(const Key('scan_height_feet_field')), '5');
    await tester.enterText(
        find.byKey(const Key('scan_height_inches_field')), '8');
    await tester.pumpAndSettle();

    expect(find.textContaining('172.7 cm'), findsOneWidget);
    expect(find.textContaining('68.0 inches in total'), findsOneWidget);

    await tester.ensureVisible(
      find.byKey(const Key('capture_front_photo_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('capture_front_photo_button')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(
      find.byKey(const Key('capture_side_photo_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('capture_side_photo_button')));
    await tester.pumpAndSettle();

    await tester.ensureVisible(
      find.byKey(const Key('submit_quick_scan_button')),
    );
    await tester.pumpAndSettle();
    await tester.tap(find.byKey(const Key('submit_quick_scan_button')));
    await tester.pumpAndSettle();

    expect(scanRepo.uploadCalled, isTrue);
    expect(find.text('Quick Scan Estimate Ready'), findsOneWidget);
  });
}
