import 'dart:typed_data';

import 'package:camera/camera.dart';
import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/account/presentation/state/account_provider.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/pages/new_order_page.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/measure/data/datasources/measurement_remote_datasource.dart';
import 'package:tailorfit_mobile/features/measure/data/repositories/measurement_repository_impl.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/domain/services/scan_photo_capture_service.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/manual_measurement_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/pages/quick_scan_page.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/premium/domain/entities/premium_entities.dart';
import 'package:tailorfit_mobile/features/premium/domain/repositories/premium_repository.dart';
import 'package:tailorfit_mobile/features/premium/presentation/state/premium_providers.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _RecordingMeasurementRepo implements MeasurementRepository {
  List<MeasurementSetSummary> sets;
  String? lastCreatedName;
  MeasurementRelationship? lastCreatedRelationship;
  Gender? lastCreatedGender;

  _RecordingMeasurementRepo({this.sets = const []});

  @override
  Future<List<MeasurementSetSummary>> getSets() async => sets;

  @override
  Future<MeasurementSet> createSet({
    String? name,
    MeasurementRelationship relationship = MeasurementRelationship.self,
    Gender? gender,
    required MeasurementValues values,
    String? notes,
  }) async {
    lastCreatedName = name;
    lastCreatedRelationship = relationship;
    lastCreatedGender = gender;
    final now = DateTime.utc(2026, 12, 13);
    final v = MeasurementVersion(
      versionId: 'VER-NEW',
      setId: 'SET-NEW',
      number: 1,
      source: MeasurementSource.manual,
      isEstimate: false,
      values: values,
      notes: notes,
      createdAtUtc: now,
    );
    return MeasurementSet(
      setId: 'SET-NEW',
      name: name ?? relationship.defaultName,
      relationship: relationship,
      current: v,
      versions: [
        MeasurementVersionSummary(
          versionId: 'VER-NEW',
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
  Future<MeasurementReminder> getReminder() async => const MeasurementReminder(
        enabled: true,
        serviceEnabled: true,
        intervalDays: 180,
        isDue: false,
      );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _RecordingScanRepo implements ScanRepository {
  double? lastHeightCm;
  String? lastTargetSetId;
  String? lastTargetName;
  MeasurementRelationship? lastTargetRelationship;
  Gender? lastTargetGender;

  @override
  Future<bool> hasCurrentBodyScanConsent() async => true;

  @override
  Future<List<ScanResult>> getMyScans() async => const [];

  @override
  Future<CreateScanUploadUrls> createScan({
    required double heightCm,
    double? weightKg,
    String? targetSetId,
    String? targetName,
    MeasurementRelationship? targetRelationship,
    Gender? targetGender,
  }) async {
    lastHeightCm = heightCm;
    lastTargetSetId = targetSetId;
    lastTargetName = targetName;
    lastTargetRelationship = targetRelationship;
    lastTargetGender = targetGender;
    return const CreateScanUploadUrls(
      scanId: 'SCN-FAM-1',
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
    await frontPhoto.deleteFromDevice();
    await sidePhoto.deleteFromDevice();
  }

  @override
  Future<void> dispatchScan(String scanId) async {}

  @override
  Future<ScanResult> getScan(String scanId) async => ScanResult(
        scanId: scanId,
        status: 'Completed',
        isEstimate: true,
        method: 'estimate',
        measurements: const BodyScanMeasurements(chestCm: 60, waistCm: 54),
        createdAtUtc: DateTime.utc(2026, 12, 13),
      );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeCaptureService implements ScanPhotoCaptureService {
  @override
  Future<CapturedScanPhoto> capturePhoto({
    required ScanPhotoPose pose,
    CameraController? controller,
  }) async =>
      CapturedScanPhoto(pose: pose, bytes: Uint8List.fromList([1, 2, 3]));
}

class _StubPremiumRepo implements PremiumRepository {
  @override
  Future<PremiumSubscription> getMySubscription() async =>
      const PremiumSubscription(
        isPremium: false,
        status: PremiumStatus.none,
        available: true,
        priceMinor: 250000,
        currency: 'NGN',
        freeScansPerMonth: 3,
        canCancel: false,
        hasPendingCheckout: false,
      );

  @override
  Future<ScanQuota> getMyScanQuota() async => ScanQuota(
        isPremium: false,
        freeScansPerMonth: 3,
        extraScansThisMonth: 0,
        usedThisMonth: 0,
        remaining: 3,
        resetsAtUtc: DateTime.utc(2027, 1, 1),
      );

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _FakeAddressesStore implements LastAddressesStore {
  @override
  Future<SavedCheckoutAddresses> load() async => const SavedCheckoutAddresses(
        deliveryAddress: OrderAddress(
          line: '10 Admiralty Way',
          city: 'Lagos',
          region: 'Lagos',
          countryCode: 'NG',
          phoneNumber: '+2348012345678',
          latitude: 6.45,
          longitude: 3.39,
        ),
        materialPickupAddress: OrderAddress(
          line: '10 Admiralty Way',
          city: 'Lagos',
          region: 'Lagos',
          countryCode: 'NG',
          phoneNumber: '+2348012345678',
          latitude: 6.45,
          longitude: 3.39,
        ),
        sameAsDelivery: true,
      );

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {}
}

class _FakeCheckoutRepo implements CheckoutRepository {
  PlaceOrderRequest? lastPlacedRequest;

  @override
  Future<List<AvailableRider>> getAvailableRiders({String? city}) async =>
      const [];

  @override
  Future<FreeTripsBalance> getFreeTrips() async => const FreeTripsBalance(
        monthlyAllowance: 0,
        monthlyUsed: 0,
        monthlyLeft: 0,
        grantedLeft: 0,
        totalLeft: 0,
        grants: [],
      );

  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) async =>
      const OrderCharges(
        lines: [
          OrderChargeLine(
            kind: OrderChargeLineKind.garment,
            amountMinor: 3500000,
            taxMinor: 0,
          ),
        ],
        totalMinor: 3500000,
        taxMinor: 0,
        currency: 'NGN',
        deliveryLegs: 2,
      );

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    lastPlacedRequest = request;
    return CustomerOrderDetail(
      orderId: 'ORD-FAM-1',
      designId: request.designId,
      tailorId: 'TLR-1',
      title: 'Silk Evening Gown',
      status: OrderStatus.placed,
      group: OrderGroup.inProgress,
      priceMinor: 3500000,
      currency: 'NGN',
      requiresMaterialPickup: true,
      deliveryMethod: request.deliveryMethod,
      placedAtUtc: DateTime.utc(2026, 12, 13),
      nextActions: const [OrderStatus.cancelled],
      events: const [],
    );
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('Family measurement entities & repository', () {
    test('Child profile is overdue after 90 days while adult uses 180 days', () {
      final now = DateTime.utc(2026, 12, 13);
      final childOld = MeasurementSetSummary(
        setId: 'SET-CHILD',
        name: 'Tobi',
        relationship: MeasurementRelationship.child,
        versionCount: 1,
        updatedAtUtc: now.subtract(const Duration(days: 100)),
        current: MeasurementVersion(
          versionId: 'VER-C1',
          setId: 'SET-CHILD',
          number: 1,
          source: MeasurementSource.manual,
          isEstimate: false,
          values: const MeasurementValues(chestCm: 58),
          createdAtUtc: now.subtract(const Duration(days: 100)),
        ),
      );
      final spouseSameAge = MeasurementSetSummary(
        setId: 'SET-SPOUSE',
        name: 'Ada',
        relationship: MeasurementRelationship.spouse,
        versionCount: 1,
        updatedAtUtc: now.subtract(const Duration(days: 100)),
        current: MeasurementVersion(
          versionId: 'VER-S1',
          setId: 'SET-SPOUSE',
          number: 1,
          source: MeasurementSource.manual,
          isEstimate: false,
          values: const MeasurementValues(chestCm: 92),
          createdAtUtc: now.subtract(const Duration(days: 100)),
        ),
      );

      expect(childOld.isOverdue(now: now), isTrue);
      expect(spouseSameAge.isOverdue(now: now), isFalse);
    });

    test('MeasurementRepositoryImpl sends relationship on createSet, updateSet, and createScan',
        () async {
      final captured = <RequestOptions>[];
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example.com'));
      dio.interceptors.add(
        InterceptorsWrapper(
          onRequest: (options, handler) {
            captured.add(options);
            if (options.path == '/api/scans') {
              handler.resolve(
                Response<Map<String, dynamic>>(
                  requestOptions: options,
                  statusCode: 201,
                  data: {
                    'scanId': 'SCN-1',
                    'frontUploadUrl': 'https://r2/front',
                    'sideUploadUrl': 'https://r2/side',
                    'status': 'AwaitingUpload',
                  },
                ),
              );
              return;
            }
            handler.resolve(
              Response<Map<String, dynamic>>(
                requestOptions: options,
                statusCode: 200,
                data: {
                  'setId': 'SET-1',
                  'name': 'Ada',
                  'relationship': 'Spouse',
                  'gender': 'Female',
                  'current': {
                    'versionId': 'VER-1',
                    'setId': 'SET-1',
                    'number': 1,
                    'source': 'Manual',
                    'isEstimate': false,
                    'values': {'chestCm': 92},
                    'createdAtUtc': '2026-12-13T10:00:00Z',
                  },
                  'versions': [],
                  'createdAtUtc': '2026-12-13T10:00:00Z',
                  'updatedAtUtc': '2026-12-13T10:00:00Z',
                },
              ),
            );
          },
        ),
      );

      final repo = MeasurementRepositoryImpl(MeasurementRemoteDatasource(dio));
      final created = await repo.createSet(
        name: 'Ada',
        relationship: MeasurementRelationship.spouse,
        gender: Gender.female,
        values: const MeasurementValues(chestCm: 92),
      );
      expect(created.relationship, MeasurementRelationship.spouse);
      expect(captured[0].data['relationship'], 'Spouse');
      expect(captured[0].data['gender'], 'Female');
      expect(created.gender, Gender.female);

      await repo.updateSet(
        setId: 'SET-1',
        name: 'Adaeze',
        relationship: MeasurementRelationship.spouse,
      );
      expect(captured[1].method, 'PATCH');
      expect(captured[1].path, '/api/measurements/sets/SET-1');

      await repo.createScan(
        heightCm: 85,
        targetName: 'Tobi',
        targetRelationship: MeasurementRelationship.child,
        targetGender: Gender.male,
      );
      expect(captured[2].data['heightCm'], 85);
      expect(captured[2].data['targetName'], 'Tobi');
      expect(captured[2].data['targetRelationship'], 'Child');
      expect(captured[2].data['targetGender'], 'Male');
    });
  });

  group('Family measurement widgets', () {
    testWidgets('ManualMeasurementPage lets customer create a Spouse profile',
        (tester) async {
      final repo = _RecordingMeasurementRepo();

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            measurementRepositoryProvider.overrideWithValue(repo),
            accountGenderProvider.overrideWithValue(null),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const ManualMeasurementPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('relationship_chip_Spouse')));
      await tester.pumpAndSettle();

      final nameField = find.byKey(const Key('measurement_profile_name_field'));
      expect(find.text('My spouse'), findsOneWidget);
      await tester.enterText(nameField, 'Ada');

      // Fill chest measurement
      final manualScroll = find.byType(Scrollable).first;
      final chestField = find.byKey(const Key('measure_field_chestCm'));
      await tester.scrollUntilVisible(
        chestField,
        250,
        scrollable: manualScroll,
      );
      await tester.ensureVisible(chestField);
      await tester.enterText(chestField, '92');

      final saveBtn = find.byKey(const Key('save_manual_measurements_button'));
      await tester.scrollUntilVisible(
        saveBtn,
        350,
        scrollable: manualScroll,
      );
      await tester.ensureVisible(saveBtn);
      await tester.pumpAndSettle();
      await tester.tap(saveBtn);
      await tester.pumpAndSettle();

      // A spouse can be either, so the app asks instead of guessing.
      expect(repo.lastCreatedName, isNull);
      final female = find.byKey(const Key('gender_Female'));
      await tester.scrollUntilVisible(
        female,
        -350,
        scrollable: manualScroll,
      );
      expect(
        find.text(
          'Choose male or female so your tailor knows who the clothes are for.',
        ),
        findsOneWidget,
      );
      await tester.ensureVisible(female);
      await tester.pumpAndSettle();
      await tester.tap(female);
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(saveBtn, 350, scrollable: manualScroll);
      await tester.ensureVisible(saveBtn);
      await tester.pumpAndSettle();
      await tester.tap(saveBtn);
      await tester.pumpAndSettle();

      expect(repo.lastCreatedGender, Gender.female);
      expect(repo.lastCreatedName, 'Ada');
      expect(repo.lastCreatedRelationship, MeasurementRelationship.spouse);
    });

    testWidgets('QuickScanPage supports targeting a new Child profile with 85 cm height',
        (tester) async {
      final scanRepo = _RecordingScanRepo();
      final measurementRepo = _RecordingMeasurementRepo();

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            scanRepositoryProvider.overrideWithValue(scanRepo),
            measurementRepositoryProvider.overrideWithValue(measurementRepo),
            scanPhotoCaptureServiceProvider
                .overrideWithValue(_FakeCaptureService()),
            premiumRepositoryProvider.overrideWithValue(_StubPremiumRepo()),
            scanPollIntervalProvider.overrideWithValue(Duration.zero),
            accountGenderProvider.overrideWithValue(null),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const QuickScanPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Who are you scanning?'), findsOneWidget);
      await tester.tap(find.byKey(const Key('scan_target_new_family')));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('scan_new_rel_Child')));
      await tester.pumpAndSettle();

      await tester.enterText(
        find.byKey(const Key('scan_new_profile_name_field')),
        'Tobi',
      );
      await tester.pumpAndSettle();

      final scanScroll = find.byType(Scrollable).first;
      final heightField = find.byKey(const Key('scan_height_field'));
      await tester.scrollUntilVisible(
        heightField,
        200,
        scrollable: scanScroll,
      );
      await tester.ensureVisible(heightField);
      await tester.enterText(heightField, '85');
      await tester.pumpAndSettle();

      final frontBtn = find.byKey(const Key('capture_front_photo_button'));
      await tester.scrollUntilVisible(
        frontBtn,
        250,
        scrollable: scanScroll,
      );
      await tester.ensureVisible(frontBtn);
      await tester.pumpAndSettle();
      await tester.tap(frontBtn);
      await tester.pumpAndSettle();

      final sideBtn = find.byKey(const Key('capture_side_photo_button'));
      await tester.ensureVisible(sideBtn);
      await tester.pumpAndSettle();
      await tester.tap(sideBtn);
      await tester.pumpAndSettle();

      final submitBtn = find.byKey(const Key('submit_quick_scan_button'));
      await tester.scrollUntilVisible(
        submitBtn,
        250,
        scrollable: scanScroll,
      );
      await tester.ensureVisible(submitBtn);
      await tester.pumpAndSettle();
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();
      expect(scanRepo.lastHeightCm, isNull);
      expect(
        find.text('Choose male or female for the new profile.'),
        findsOneWidget,
      );

      final male = find.byKey(const Key('scan_new_gender_Male'));
      await tester.ensureVisible(male);
      await tester.pumpAndSettle();
      await tester.tap(male);
      await tester.pumpAndSettle();
      await tester.ensureVisible(submitBtn);
      await tester.pumpAndSettle();
      await tester.tap(submitBtn);
      await tester.pumpAndSettle();

      expect(scanRepo.lastTargetGender, Gender.male);
      expect(scanRepo.lastHeightCm, 85);
      expect(scanRepo.lastTargetName, 'Tobi');
      expect(scanRepo.lastTargetRelationship, MeasurementRelationship.child);
    });

    testWidgets('NewOrderPage lets customer pick who the order is for and shows overdue child hint',
        (tester) async {
      // Tall enough to show the whole page: a scroll that starts on the address
      // map moves the map instead.
      tester.view.physicalSize = const Size(2400, 9000);
      addTearDown(tester.view.reset);
      final now = DateTime.now().toUtc();
      final measurementRepo = _RecordingMeasurementRepo(
        sets: [
          MeasurementSetSummary(
            setId: 'SET-SELF',
            name: 'My measurements',
            relationship: MeasurementRelationship.self,
            gender: Gender.female,
            versionCount: 1,
            updatedAtUtc: now.subtract(const Duration(days: 10)),
            current: MeasurementVersion(
              versionId: 'VER-SELF',
              setId: 'SET-SELF',
              number: 1,
              source: MeasurementSource.manual,
              isEstimate: false,
              values: const MeasurementValues(chestCm: 100),
              createdAtUtc: now.subtract(const Duration(days: 10)),
            ),
          ),
          MeasurementSetSummary(
            setId: 'SET-SPOUSE',
            name: 'Ada',
            relationship: MeasurementRelationship.spouse,
            gender: Gender.female,
            versionCount: 1,
            updatedAtUtc: now.subtract(const Duration(days: 20)),
            current: MeasurementVersion(
              versionId: 'VER-SPOUSE',
              setId: 'SET-SPOUSE',
              number: 1,
              source: MeasurementSource.manual,
              isEstimate: false,
              values: const MeasurementValues(chestCm: 92),
              createdAtUtc: now.subtract(const Duration(days: 20)),
            ),
          ),
          MeasurementSetSummary(
            setId: 'SET-CHILD',
            name: 'Tobi',
            relationship: MeasurementRelationship.child,
            gender: Gender.female,
            versionCount: 1,
            updatedAtUtc: now.subtract(const Duration(days: 120)),
            current: MeasurementVersion(
              versionId: 'VER-CHILD',
              setId: 'SET-CHILD',
              number: 1,
              source: MeasurementSource.manual,
              isEstimate: false,
              values: const MeasurementValues(chestCm: 58),
              createdAtUtc: now.subtract(const Duration(days: 120)),
            ),
          ),
        ],
      );
      final checkoutRepo = _FakeCheckoutRepo();

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            appConfigProvider.overrideWithValue(
              const AppConfig(apiBaseUrl: 'https://api.example'),
            ),
            checkoutRepositoryProvider.overrideWithValue(checkoutRepo),
            measurementRepositoryProvider.overrideWithValue(measurementRepo),
            lastAddressesStoreProvider.overrideWithValue(_FakeAddressesStore()),
            quoteDebounceDurationProvider.overrideWithValue(Duration.zero),
            defaultCountryCodeProvider.overrideWithValue('NG'),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const NewOrderPage(
              design: DesignDetail(
                designId: 'DSN-GOWN',
                tailorId: 'TLR-W1',
                tailorBusinessName: 'Zara Womens Atelier',
                tailorCity: 'Lagos',
                tailorCountryCode: 'NG',
                title: 'Silk Evening Gown',
                category: DesignCategory.gown,
                priceMinor: 3500000,
                currency: 'NGN',
                turnaroundDays: 7,
                completedOrders: 10,
                ratingCount: 4,
                isAvailable: true,
                photos: [],
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('1. Who is this order for?'), findsOneWidget);
      expect(find.text('Spouse · Female'), findsOneWidget);
      expect(find.text('Child · Female'), findsOneWidget);
      expect(
        find.byKey(const Key('measurement_overdue_hint_SET-CHILD')),
        findsOneWidget,
      );

      // Pick spouse (Ada) for the women's tailor gown order
      final spouseCard = find.byKey(const Key('measurement_set_card_SET-SPOUSE'));
      await tester.ensureVisible(spouseCard);
      await tester.tap(spouseCard);
      await tester.pumpAndSettle();

      final verticalScroll = find.byType(Scrollable).first;
      final termsFinder = find.byKey(const Key('cancellation-terms-accept'));
      await tester.scrollUntilVisible(
        termsFinder,
        250,
        scrollable: verticalScroll,
      );
      await tester.ensureVisible(termsFinder);
      await tester.pumpAndSettle();
      await tester.tap(termsFinder);
      await tester.pumpAndSettle();

      final placeBtn = find.byKey(const Key('place_order_button'));
      await tester.scrollUntilVisible(
        placeBtn,
        250,
        scrollable: verticalScroll,
      );
      await tester.ensureVisible(placeBtn);
      await tester.pumpAndSettle();
      await tester.tap(placeBtn);
      await tester.pumpAndSettle();

      expect(checkoutRepo.lastPlacedRequest?.measurementVersionId, 'VER-SPOUSE');
    });
  });
}
