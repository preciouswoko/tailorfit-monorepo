import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/services/camera_photo_picker.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/compliance/domain/entities/due_diligence.dart';
import 'package:tailorfit_mobile/features/compliance/presentation/state/compliance_provider.dart';
import 'package:tailorfit_mobile/features/earnings/domain/entities/earnings_entities.dart';
import 'package:tailorfit_mobile/features/earnings/domain/repositories/earnings_repository.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/pages/earnings_page.dart';
import 'package:tailorfit_mobile/features/earnings/presentation/state/earnings_providers.dart';
import 'package:tailorfit_mobile/features/legal/domain/entities/legal_document.dart';
import 'package:tailorfit_mobile/features/legal/domain/repositories/legal_repository.dart';
import 'package:tailorfit_mobile/features/legal/presentation/state/legal_provider.dart';
import 'package:tailorfit_mobile/features/rider/domain/entities/rider_entities.dart';
import 'package:tailorfit_mobile/features/rider/domain/repositories/rider_repository.dart';
import 'package:tailorfit_mobile/features/rider/domain/services/rider_location_service.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_handover_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_onboarding_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_trip_detail_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/pages/rider_trips_page.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_offers_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/state/rider_profile_provider.dart';
import 'package:tailorfit_mobile/features/rider/presentation/widgets/rider_profile_section.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

class _FakeLocationService implements RiderLocationService {
  RiderLocationPermissionState permission =
      RiderLocationPermissionState.granted;
  RiderCoords? coords = const RiderCoords(latitude: 6.45, longitude: 3.40);

  @override
  Future<RiderLocationPermissionState> checkPermission() async => permission;

  @override
  Future<RiderLocationPermissionState> requestPermission() async => permission;

  @override
  Future<RiderCoords?> getCurrentCoordinates() async => coords;

  @override
  Future<void> startForegroundSession() async {}

  @override
  Future<void> stopForegroundSession() async {}
}

class _FakeExternalLauncher implements RiderExternalLauncher {
  String? lastPhone;
  (double, double)? lastNav;

  @override
  Future<void> callPhone(String phoneNumber) async {
    lastPhone = phoneNumber;
  }

  @override
  Future<void> navigateTo({
    required double latitude,
    required double longitude,
    String? label,
  }) async {
    lastNav = (latitude, longitude);
  }
}

class _FakeRiderRepo implements RiderRepository {
  RiderProfile? profile;
  List<RiderTripOffer> offers;
  Map<RiderTripGroup, List<RiderTrip>> tripsByGroup;
  RiderTrip? singleTrip;
  Object? goOnlineError;
  Object? acceptOfferError;
  Object? photoUploadError;
  Object? handoverError;
  ConfirmHandoverInput? lastHandoverInput;
  ({String orderId, String subject, String description})? lastTicket;
  int getTripCalls = 0;

  _FakeRiderRepo({
    this.profile,
    this.offers = const [],
    this.tripsByGroup = const {},
    this.singleTrip,
  });

  bool goOfflineCalled = false;

  List<GoodsToPassOn> goodsToPassOn = const [];

  @override
  Future<List<GoodsToPassOn>> listGoodsToPassOn() async => goodsToPassOn;

  @override
  Future<RiderProfile?> getMyProfile() async => profile;

  @override
  Future<RiderProfile> saveMyProfile(SaveRiderProfileInput input) async {
    profile = RiderProfile(
      riderId: 'r-1',
      userId: 'u-1',
      vehicleType: input.vehicleType,
      plateNumber: input.plateNumber,
      licenceNumber: input.licenceNumber,
      licenceExpiry: input.licenceExpiry,
      city: input.city,
      countryCode: input.countryCode,
      status: RiderVerificationStatus.draft,
      isOnline: false,
      documents: const [],
      missingDocuments: const [
        RiderDocumentType.licencePhoto,
        RiderDocumentType.vehiclePhoto,
      ],
      createdAtUtc: DateTime.utc(2026, 12, 10),
      updatedAtUtc: DateTime.utc(2026, 12, 12),
    );
    return profile!;
  }

  @override
  Future<void> uploadDocument({
    required RiderDocumentType type,
    required Uint8List bytes,
    required String contentType,
  }) async {
    if (profile == null) return;
    final nextDocs = [
      ...profile!.documents,
      RiderDocument(
        documentId: 'doc-${type.apiValue}',
        type: type,
        contentType: contentType,
        uploadedAtUtc: DateTime.utc(2026, 12, 12),
      ),
    ];
    final nextMissing =
        profile!.missingDocuments.where((m) => m != type).toList();
    profile = RiderProfile(
      riderId: profile!.riderId,
      userId: profile!.userId,
      vehicleType: profile!.vehicleType,
      plateNumber: profile!.plateNumber,
      licenceNumber: profile!.licenceNumber,
      licenceExpiry: profile!.licenceExpiry,
      city: profile!.city,
      countryCode: profile!.countryCode,
      status: profile!.status,
      rejectionReason: profile!.rejectionReason,
      isOnline: profile!.isOnline,
      documents: nextDocs,
      missingDocuments: nextMissing,
      createdAtUtc: profile!.createdAtUtc,
      updatedAtUtc: DateTime.utc(2026, 12, 12),
    );
  }

  @override
  Future<void> deleteDocument(String documentId) async {}

  @override
  Future<RiderProfile> submitKyc() async {
    profile = RiderProfile(
      riderId: profile!.riderId,
      userId: profile!.userId,
      vehicleType: profile!.vehicleType,
      plateNumber: profile!.plateNumber,
      licenceNumber: profile!.licenceNumber,
      licenceExpiry: profile!.licenceExpiry,
      city: profile!.city,
      countryCode: profile!.countryCode,
      status: RiderVerificationStatus.pending,
      isOnline: false,
      documents: profile!.documents,
      missingDocuments: const [],
      submittedAtUtc: DateTime.utc(2026, 12, 12, 11),
      createdAtUtc: profile!.createdAtUtc,
      updatedAtUtc: DateTime.utc(2026, 12, 12, 11),
    );
    return profile!;
  }

  @override
  Future<RiderProfile> goOnline() async {
    if (goOnlineError != null) throw goOnlineError!;
    profile = profile!.copyWith(isOnline: true);
    return profile!;
  }

  @override
  Future<RiderProfile> goOffline() async {
    goOfflineCalled = true;
    profile = profile!.copyWith(isOnline: false);
    return profile!;
  }

  @override
  Future<RiderLocationPingResult> sendLocationPing({
    required double latitude,
    required double longitude,
  }) async =>
      RiderLocationPingResult(
        riderId: 'r-1',
        acceptedAtUtc: DateTime.now().toUtc(),
        nextPingAfterUtc:
            DateTime.now().toUtc().add(const Duration(seconds: 10)),
      );

  @override
  Future<List<RiderTripOffer>> listOffers() async => offers;

  @override
  Future<TripOfferAnswer> acceptOffer(String offerId) async {
    if (acceptOfferError != null) throw acceptOfferError!;
    return TripOfferAnswer(
      offerId: offerId,
      status: 'Accepted',
      trip: singleTrip,
    );
  }

  @override
  Future<TripOfferAnswer> declineOffer(String offerId) async =>
      TripOfferAnswer(offerId: offerId, status: 'Declined');

  @override
  Future<RiderTripPage> listTrips({
    RiderTripGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async {
    final items = tripsByGroup[group ?? RiderTripGroup.active] ?? const [];
    return RiderTripPage(
      items: items,
      page: page,
      pageSize: pageSize,
      total: items.length,
    );
  }

  @override
  Future<RiderTrip> getTrip(String tripId) async {
    getTripCalls++;
    return singleTrip!;
  }

  @override
  Future<String> uploadHandoverPhoto({
    required String tripId,
    required HandoverStage stage,
    required Uint8List bytes,
    required String contentType,
  }) async {
    if (photoUploadError != null) throw photoUploadError!;
    return 'handovers/$tripId/${stage.urlSegment}.jpg';
  }

  @override
  Future<RiderTrip> confirmHandover({
    required String tripId,
    required HandoverStage stage,
    required ConfirmHandoverInput input,
  }) async {
    lastHandoverInput = input;
    if (handoverError != null) {
      final err = handoverError!;
      handoverError = null;
      throw err;
    }
    singleTrip = RiderTrip(
      tripId: tripId,
      orderId: singleTrip!.orderId,
      kind: singleTrip!.kind,
      status: stage == HandoverStage.dropoff
          ? RiderTripStatus.completed
          : RiderTripStatus.assigned,
      fromArea: singleTrip!.fromArea,
      toArea: singleTrip!.toArea,
      distanceMeters: singleTrip!.distanceMeters,
      riderPayMinor: singleTrip!.riderPayMinor,
      currency: singleTrip!.currency,
      assignedAtUtc: singleTrip!.assignedAtUtc,
      pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10, 20),
      droppedOffAtUtc: stage == HandoverStage.dropoff
          ? DateTime.utc(2026, 12, 12, 10, 45)
          : null,
      nextHandover:
          stage == HandoverStage.pickup ? HandoverStage.dropoff : null,
      stops: stage == HandoverStage.dropoff ? null : singleTrip!.stops,
    );
    return singleTrip!;
  }

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {
    lastTicket = (orderId: orderId, subject: subject, description: description);
  }

  @override
  Future<void> raiseOrderDispute({
    required String orderId,
    required String reason,
  }) async {}

  @override
  Future<RiderTrip> reportCustomerUnavailable({
    required String tripId,
    required double latitude,
    required double longitude,
    String? note,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}

class _FakeLegalRepo implements LegalRepository {
  @override
  Future<List<LegalDocument>> getCurrentDocuments({String? role}) async => [
        LegalDocument(
          id: 'doc-fl',
          kind: LegalDocument.fabricLiabilityKind,
          version: '2026-12-01',
          title: 'Fabric Care and Liability Agreement',
          body: 'You agree to protect fabrics and garments in transit.',
          publishedAtUtc: DateTime.utc(2026, 12, 1),
          isPlaceholder: false,
        ),
      ];

  @override
  Future<MyTermsStatus> getMyTermsStatus() async => MyTermsStatus(
        allAccepted: true,
        pending: const [],
        accepted: [
          AcceptedTerms(
            kind: LegalDocument.fabricLiabilityKind,
            version: '2026-12-01',
            acceptedAtUtc: DateTime.utc(2026, 12, 10),
          ),
        ],
      );

  @override
  Future<MyTermsStatus> acceptTerms(List<TermsReference> items) =>
      getMyTermsStatus();
}

class _FakeEarningsRepo implements EarningsRepository {
  final List<PayoutItem> payouts;
  final int? totalOverride;

  _FakeEarningsRepo(this.payouts, {this.totalOverride});

  @override
  Future<PayoutAccount?> getPayoutAccount() async => null;

  @override
  Future<List<PayoutBank>> listBanks() async => const [];

  @override
  Future<PayoutAccount> savePayoutAccount({
    required String bankCode,
    required String accountNumber,
    String? locationHeader,
  }) =>
      throw UnimplementedError();

  @override
  Future<PayoutPage> listMyPayouts({
    PayoutStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      PayoutPage(
        items: payouts,
        page: 1,
        pageSize: 20,
        total: totalOverride ?? payouts.length,
      );

  @override
  Future<FabricInvoicePage> listFabricInvoices({
    FabricInvoiceStatus? status,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const FabricInvoicePage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {}

  @override
  Future<TailorDebt> getTailorDebt() async => const TailorDebt(
        tailorUserId: 'tailor-1',
        owedMinor: 0,
        currency: 'NGN',
        entries: [],
      );
}

RiderProfile _profile({
  RiderVerificationStatus status = RiderVerificationStatus.verified,
  bool isOnline = false,
  String? rejectionReason,
  List<RiderDocumentType> missingDocuments = const [],
}) {
  return RiderProfile(
    riderId: 'r-1',
    userId: 'u-1',
    vehicleType: VehicleType.motorcycle,
    plateNumber: 'LSD-123-AA',
    licenceNumber: 'LIC-9988',
    licenceExpiry: DateTime(2028, 6, 30),
    city: 'Lagos',
    countryCode: 'NG',
    status: status,
    rejectionReason: rejectionReason,
    isOnline: isOnline,
    documents: const [],
    missingDocuments: missingDocuments,
    submittedAtUtc: status == RiderVerificationStatus.pending
        ? DateTime.utc(2026, 12, 11, 14, 30)
        : null,
    createdAtUtc: DateTime.utc(2026, 12, 10),
    updatedAtUtc: DateTime.utc(2026, 12, 11),
  );
}

RiderTrip _activeTrip({
  TripKind kind = TripKind.materialPickup,
  HandoverStage? nextHandover = HandoverStage.pickup,
  DateTime? pickedUpAtUtc,
  bool? nextHandoverNeedsPin = true,
  DateTime? handoverLockedUntilUtc,
}) {
  return RiderTrip(
    tripId: 'trip-1',
    orderId: 'ord-1',
    kind: kind,
    status: RiderTripStatus.assigned,
    fromArea: 'Lekki Phase 1',
    toArea: 'Victoria Island',
    distanceMeters: 4500,
    riderPayMinor: 180000,
    currency: 'NGN',
    assignedAtUtc: DateTime.utc(2026, 12, 12, 10),
    nextHandover: nextHandover,
    pickedUpAtUtc: pickedUpAtUtc,
    nextHandoverNeedsPin: nextHandoverNeedsPin,
    handoverLockedUntilUtc: handoverLockedUntilUtc,
    stops: const [
      RiderTripStop(
        stage: HandoverStage.pickup,
        party: HandoverParty.customer,
        name: 'Ada Okafor',
        addressLine: '12 Admiralty Way',
        city: 'Lagos',
        countryCode: 'NG',
        directions: 'Blue gate',
        phoneNumber: '+2348012345678',
        latitude: 6.44,
        longitude: 3.47,
      ),
      RiderTripStop(
        stage: HandoverStage.dropoff,
        party: HandoverParty.tailor,
        name: 'Aso Oke Atelier',
        addressLine: '14 Adeola Odeku St',
        city: 'Lagos',
        countryCode: 'NG',
        directions: null,
        phoneNumber: null,
        latitude: 6.43,
        longitude: 3.42,
      ),
    ],
  );
}

final _compliance = DueDiligenceStatus(
  userId: 'u-1',
  role: 'Rider',
  level: DueDiligenceLevel.verified,
  missing: const [],
  nextOfKin: null,
  guarantors: [
    Guarantor(
      id: 'g-1',
      fullName: 'Chidi Eze',
      relationship: 'Brother',
      phoneNumber: '+2348022223333',
      address: '10 Marina',
      occupation: 'Engineer',
      idType: GuarantorIdType.nin,
      idNumber: '12345678901',
      status: GuarantorStatus.verified,
      createdAtUtc: DateTime.utc(2026, 12, 10),
    ),
    Guarantor(
      id: 'g-2',
      fullName: 'Bola Ade',
      relationship: 'Friend',
      phoneNumber: '+2348033334444',
      address: '5 Ikoyi Rd',
      occupation: 'Trader',
      idType: GuarantorIdType.nin,
      idNumber: '10987654321',
      status: GuarantorStatus.pending,
      createdAtUtc: DateTime.utc(2026, 12, 10),
    ),
  ],
  guarantorsRequired: 2,
  canRiderGoOnline: true,
);

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('RiderOnboardingPage widget tests', () {
    testWidgets(
        'validates required fields, shows missingDocuments checklist and Rejected reason banner',
        (tester) async {
      final repo = _FakeRiderRepo(
        profile: _profile(
          status: RiderVerificationStatus.rejected,
          rejectionReason: 'Number plate is blurry in vehicle photo.',
          missingDocuments: const [RiderDocumentType.vehiclePhoto],
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            dueDiligenceStatusProvider.overrideWith((_) async => _compliance),
            cameraPhotoPickerProvider.overrideWithValue(
              () async => (
                bytes: Uint8List.fromList([1, 2, 3]),
                contentType: 'image/jpeg',
              ),
            ),
          ],
          child: const MaterialApp(home: RiderOnboardingPage()),
        ),
      );
      await tester.pumpAndSettle();

      // Rejected banner shows rejectionReason
      expect(
        find.text('Number plate is blurry in vehicle photo.'),
        findsOneWidget,
      );

      // Clear plate number -> validation error
      await tester.enterText(
        find.byKey(const Key('rider_plate_number_field')),
        '',
      );
      await tester.ensureVisible(
        find.byKey(const Key('save_rider_profile_button')),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('save_rider_profile_button')));
      await tester.pumpAndSettle();
      expect(find.text('Plate number is required.'), findsOneWidget);

      // Missing documents checklist shows VehiclePhoto and disables Submit until uploaded
      await tester.scrollUntilVisible(
        find.byKey(const Key('submit_rider_kyc_button')),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.ensureVisible(
        find.byKey(const Key('upload_doc_VehiclePhoto')),
      );
      await tester.pumpAndSettle();
      expect(find.byKey(const Key('rider_missing_documents_text')),
          findsOneWidget);
      final submitBefore = tester.widget<ElevatedButton>(
        find.descendant(
          of: find.byKey(const Key('submit_rider_kyc_button')),
          matching: find.byType(ElevatedButton),
        ),
      );
      expect(submitBefore.onPressed, isNull);

      // Upload missing vehicle photo -> Submit enables
      await tester.tap(find.byKey(const Key('upload_doc_VehiclePhoto')));
      await tester.pumpAndSettle();
      final submitAfter = tester.widget<ElevatedButton>(
        find.descendant(
          of: find.byKey(const Key('submit_rider_kyc_button')),
          matching: find.byType(ElevatedButton),
        ),
      );
      expect(submitAfter.onPressed, isNotNull);
    });
  });

  group('RiderTripsPage online 409 and job offers widget tests', () {
    testWidgets('shows 409 online conflict banner with action button',
        (tester) async {
      final repo = _FakeRiderRepo(
        profile: _profile(isOnline: false),
      )..goOnlineError = const ConflictFailure(
          'At least 1 Verified guarantor is required before going online.',
        );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            riderLocationServiceProvider
                .overrideWithValue(_FakeLocationService()),
            riderOfferPollIntervalProvider
                .overrideWithValue(const Duration(hours: 1)),
            riderOfferAlertCallbackProvider.overrideWithValue(() async {}),
          ],
          child: const MaterialApp(home: Scaffold(body: RiderTripsPage())),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('rider_online_switch')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          'At least 1 Verified guarantor is required before going online.',
        ),
        findsOneWidget,
      );
      expect(find.text('Manage guarantors'), findsOneWidget);
    });

    testWidgets(
        'shows friendly setup rider profile banner when toggling online without a profile',
        (tester) async {
      final repo = _FakeRiderRepo(profile: null);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            riderLocationServiceProvider
                .overrideWithValue(_FakeLocationService()),
            riderOfferPollIntervalProvider
                .overrideWithValue(const Duration(hours: 1)),
            riderOfferAlertCallbackProvider.overrideWithValue(() async {}),
          ],
          child: const MaterialApp(home: Scaffold(body: RiderTripsPage())),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('rider_online_switch')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          'Complete your rider profile and vehicle details before going online.',
        ),
        findsOneWidget,
      );
      expect(find.text('Set up rider profile'), findsOneWidget);
    });

    testWidgets('shows offer countdown and drops offer card on Accept 409',
        (tester) async {
      final repo = _FakeRiderRepo(
        profile: _profile(isOnline: true),
        offers: [
          RiderTripOffer(
            offerId: 'off-1',
            tripId: 'trip-1',
            orderId: 'ord-1',
            kind: TripKind.materialPickup,
            fromArea: 'Lekki Phase 1',
            toArea: 'Victoria Island',
            distanceMeters: 4500,
            riderPayMinor: 180000,
            currency: 'NGN',
            offeredAtUtc: DateTime.now().toUtc(),
            expiresAtUtc:
                DateTime.now().toUtc().add(const Duration(seconds: 25)),
          ),
        ],
      )..acceptOfferError =
          const ConflictFailure('This offer was already taken.');

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            riderLocationServiceProvider
                .overrideWithValue(_FakeLocationService()),
            riderOfferPollIntervalProvider
                .overrideWithValue(const Duration(hours: 1)),
            riderOfferAlertCallbackProvider.overrideWithValue(() async {}),
          ],
          child: const MaterialApp(home: Scaffold(body: RiderTripsPage())),
        ),
      );
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 50));

      expect(find.text('Fabric pickup'), findsOneWidget);
      expect(find.text('You earn ₦1,800'), findsOneWidget);
      expect(find.text('Lekki Phase 1 → Victoria Island'), findsOneWidget);
      expect(
          find.byKey(const Key('rider_offer_countdown_off-1')), findsOneWidget);

      await tester.tap(find.byKey(const Key('accept_offer_button_off-1')));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 50));

      expect(find.byKey(const Key('rider_offer_card_off-1')), findsNothing);
      expect(
        find.text('This offer was already taken.'),
        findsAtLeastNWidgets(1),
      );
    });

    testWidgets('blocks going offline while an active trip is in progress',
        (tester) async {
      final repo = _FakeRiderRepo(
        profile: _profile(isOnline: true),
        tripsByGroup: {
          RiderTripGroup.active: [_activeTrip()],
        },
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            riderLocationServiceProvider
                .overrideWithValue(_FakeLocationService()),
            riderOfferPollIntervalProvider
                .overrideWithValue(const Duration(hours: 1)),
            riderOfferAlertCallbackProvider.overrideWithValue(() async {}),
          ],
          child: const MaterialApp(home: Scaffold(body: RiderTripsPage())),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('rider_online_switch')));
      await tester.pumpAndSettle();

      expect(
        find.textContaining('Finish your active trip before going offline'),
        findsOneWidget,
      );
      expect(repo.goOfflineCalled, isFalse);
      await tester.tap(
        find.byKey(const Key('rider_active_trip_offline_ok_button')),
      );
      await tester.pumpAndSettle();
    });
  });

  group('RiderTripDetailPage widget tests', () {
    testWidgets(
        'renders step bar from RiderTrip, hides Call when tailor phoneNumber is null, shows carrying-goods reminder',
        (tester) async {
      final launcher = _FakeExternalLauncher();
      final repo = _FakeRiderRepo(
        singleTrip: _activeTrip(
          nextHandover: HandoverStage.dropoff,
          pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10, 15),
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            riderExternalLauncherProvider.overrideWithValue(launcher),
          ],
          child: const MaterialApp(
            home: RiderTripDetailPage(tripId: 'trip-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // Step bar shows In transit as current
      expect(
        find.byKey(const Key('rider_step_In transit_current')),
        findsOneWidget,
      );
      // Carrying goods liability banner visible
      expect(
        find.byKey(const Key('rider_carrying_goods_banner')),
        findsOneWidget,
      );
      // Customer pickup stop has Call button; tailor dropoff stop hides Call button (phoneNumber == null)
      expect(find.byKey(const Key('rider_stop_call_pickup')), findsOneWidget);
      expect(find.byKey(const Key('rider_stop_call_dropoff')), findsNothing);

      // Navigate launches maps coordinates
      await tester.tap(find.byKey(const Key('rider_stop_navigate_pickup')));
      expect(launcher.lastNav, (6.44, 3.47));
    });
  });

  group('RiderHandoverPage widget tests', () {
    Widget buildHandoverApp({
      required _FakeRiderRepo repo,
      required HandoverStage stage,
      RiderTrip? initialTrip,
    }) {
      return ProviderScope(
        overrides: [
          riderRepositoryProvider.overrideWithValue(repo),
          riderLocationServiceProvider
              .overrideWithValue(_FakeLocationService()),
          cameraPhotoPickerProvider.overrideWithValue(
            () async => (
              bytes: Uint8List.fromList([1, 2, 3]),
              contentType: 'image/jpeg',
            ),
          ),
        ],
        child: MaterialApp(
          home: RiderHandoverPage(
            tripId: 'trip-1',
            stage: stage,
            initialTrip: initialTrip,
          ),
        ),
      );
    }

    testWidgets(
        'handles code entry, wrong code (400), lock countdown (429), on-hold reload (409), and photo skipped on 503',
        (tester) async {
      final trip = _activeTrip(
        kind: TripKind.materialPickup,
        nextHandover: HandoverStage.pickup,
        nextHandoverNeedsPin: true,
      );
      final repo = _FakeRiderRepo(singleTrip: trip)
        ..photoUploadError = const ServerFailure('Storage unavailable', 503);

      await tester.pumpWidget(
        buildHandoverApp(
          repo: repo,
          stage: HandoverStage.pickup,
          initialTrip: trip,
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text(
          'Ask the customer for their 4-digit code. They read it from their app.',
        ),
        findsOneWidget,
      );

      // Optional photo 503 does not block handover
      await tester.tap(find.byKey(const Key('handover_take_photo_button')));
      await tester.pumpAndSettle();
      expect(
        find.textContaining('carry on without a photo'),
        findsOneWidget,
      );

      // Tick local checklist item
      await tester.tap(find.byKey(const Key('handover_check_0')));
      await tester.pumpAndSettle();

      // 400 wrong code clears field & shows tries left
      repo.handoverError = const ValidationFailure('Wrong code. 2 tries left.');
      await tester.enterText(
          find.byKey(const Key('handover_code_field')), '1111');
      await tester.scrollUntilVisible(
        find.byKey(const Key('confirm_handover_submit_button')),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(find.byKey(const Key('confirm_handover_submit_button')));
      await tester.pumpAndSettle();
      expect(find.text('Wrong code. 2 tries left.'), findsOneWidget);
      final field = tester.widget<TextField>(
        find.byKey(const Key('handover_code_field')),
      );
      expect(field.controller?.text, isEmpty);

      // 409 on hold reloads trip
      final loadsBefore409 = repo.getTripCalls;
      repo.handoverError =
          const ConflictFailure('Order is on hold (disputed).');
      await tester.enterText(
          find.byKey(const Key('handover_code_field')), '4821');
      await tester.tap(find.byKey(const Key('confirm_handover_submit_button')));
      await tester.pumpAndSettle();
      expect(find.text('Order is on hold (disputed).'), findsOneWidget);
      expect(repo.getTripCalls, greaterThan(loadsBefore409));

      // 429 locked shows countdown and new-code notice
      repo.handoverError = HandoverLockedFailure(
        'Too many wrong codes.',
        handoverLockedUntilUtc:
            DateTime.now().toUtc().add(const Duration(minutes: 10)),
      );
      await tester.enterText(
          find.byKey(const Key('handover_code_field')), '9999');
      await tester.tap(find.byKey(const Key('confirm_handover_submit_button')));
      await tester.pump();
      await tester.pump(const Duration(milliseconds: 50));

      expect(find.byKey(const Key('handover_locked_banner')), findsOneWidget);
      expect(
        find.text("We've sent a new code to the customer."),
        findsOneWidget,
      );
    });

    testWidgets('skips code input when nextHandoverNeedsPin is false',
        (tester) async {
      final trip = _activeTrip(
        kind: TripKind.delivery,
        nextHandover: HandoverStage.dropoff,
        pickedUpAtUtc: DateTime.utc(2026, 12, 12, 10, 15),
        nextHandoverNeedsPin: false,
      );
      final repo = _FakeRiderRepo(singleTrip: trip);

      await tester.pumpWidget(
        buildHandoverApp(
          repo: repo,
          stage: HandoverStage.dropoff,
          initialTrip: trip,
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('No code needed for this customer.'), findsOneWidget);
      expect(find.byKey(const Key('handover_code_field')), findsNothing);
      expect(find.text('This marks the order delivered.'), findsOneWidget);

      await tester.tap(find.byKey(const Key('handover_check_0')));
      await tester.pumpAndSettle();
      await tester.scrollUntilVisible(
        find.byKey(const Key('confirm_handover_submit_button')),
        200,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.tap(find.byKey(const Key('confirm_handover_submit_button')));
      await tester.pumpAndSettle();

      expect(repo.lastHandoverInput, isNotNull);
      expect(repo.lastHandoverInput!.code, isNull);
    });
  });

  group('RiderProfileSection & Rider Earnings totals widget tests', () {
    testWidgets(
        'RiderProfileSection shows Fabric Liability version & date and opens LegalDocumentSheet',
        (tester) async {
      final repo = _FakeRiderRepo(profile: _profile());
      final router = GoRouter(
        initialLocation: '/',
        routes: [
          GoRoute(
            path: '/',
            builder: (_, __) => const Scaffold(
              body: SingleChildScrollView(child: RiderProfileSection()),
            ),
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            riderRepositoryProvider.overrideWithValue(repo),
            dueDiligenceStatusProvider.overrideWith((_) async => _compliance),
            legalRepositoryProvider.overrideWithValue(_FakeLegalRepo()),
          ],
          child: MaterialApp.router(routerConfig: router),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.text(
          'Fabric Care and Liability Agreement v2026-12-01, accepted 10 Dec 2026',
        ),
        findsOneWidget,
      );

      await tester.tap(
        find.byKey(const Key('rider_read_fabric_liability_button')),
      );
      await tester.pumpAndSettle();
      expect(
        find.text('You agree to protect fabrics and garments in transit.'),
        findsOneWidget,
      );
    });

    testWidgets(
        'Rider EarningsPage shows this week and all time totals from paid and pending payouts',
        (tester) async {
      final now = DateTime.now().toUtc();
      final oldDate = now.subtract(const Duration(days: 20));
      final earningsRepo = _FakeEarningsRepo([
        PayoutItem(
          payoutId: 'p-1',
          userId: 'u-1',
          kind: 'Rider',
          purpose: PayoutPurpose.tripPay,
          orderId: 'ord-1',
          tripId: 'trip-1',
          amountMinor: 180000,
          currency: 'NGN',
          status: PayoutStatus.paid,
          attempts: 1,
          createdAtUtc: now,
        ),
        PayoutItem(
          payoutId: 'p-2',
          userId: 'u-1',
          kind: 'Rider',
          purpose: PayoutPurpose.tripPay,
          orderId: 'ord-2',
          tripId: 'trip-2',
          amountMinor: 220000,
          currency: 'NGN',
          status: PayoutStatus.queued,
          attempts: 0,
          createdAtUtc: oldDate,
        ),
      ]);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            earningsRepositoryProvider.overrideWithValue(earningsRepo),
          ],
          child: MaterialApp(
            home: Scaffold(
              body: EarningsPage(
                showTotalsSummary: true,
                onOpenOrder: (_) {},
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('₦1,800'), findsAtLeastNWidgets(1));
      expect(find.text('₦4,000'), findsOneWidget);
      expect(find.text('All time'), findsOneWidget);
      expect(
        find.text('Totals are from loaded paid and pending payouts.'),
        findsOneWidget,
      );

      // When more pages exist, label makes clear the total covers loaded pages only
      final pagedRepo = _FakeEarningsRepo(
        [
          PayoutItem(
            payoutId: 'p-1',
            userId: 'u-1',
            kind: 'Rider',
            purpose: PayoutPurpose.tripPay,
            orderId: 'ord-1',
            tripId: 'trip-1',
            amountMinor: 180000,
            currency: 'NGN',
            status: PayoutStatus.paid,
            attempts: 1,
            createdAtUtc: now,
          ),
        ],
        totalOverride: 25,
      );
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            earningsRepositoryProvider.overrideWithValue(pagedRepo),
          ],
          child: MaterialApp(
            home: Scaffold(
              body: EarningsPage(
                showTotalsSummary: true,
                onOpenOrder: (_) {},
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Loaded total'), findsOneWidget);
      expect(
        find.textContaining('scroll to load more'),
        findsOneWidget,
      );
    });
  });
}
