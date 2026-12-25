import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/account/presentation/state/account_provider.dart';
import 'package:tailorfit_mobile/features/account/domain/entities/user_profile.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/auth_session.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/auth/presentation/state/auth_controller.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/checkout/data/datasources/checkout_remote_datasource.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/pages/new_order_page.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/handover_pin_setting.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/entities/payment_entities.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_order_detail_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/measure/presentation/widgets/estimate_badge.dart';
import 'package:tailorfit_mobile/features/notifications/domain/entities/app_notification.dart';
import 'package:tailorfit_mobile/features/notifications/domain/repositories/notifications_repository.dart';
import 'package:tailorfit_mobile/features/notifications/presentation/state/notifications_provider.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../support/scroll_past_map.dart';

class _FakeMeasurementRepository implements MeasurementRepository {
  List<MeasurementSetSummary> sets;

  _FakeMeasurementRepository(this.sets);

  Gender? lastSavedGender;

  @override
  Future<MeasurementSet> updateSet({
    required String setId,
    String? name,
    MeasurementRelationship? relationship,
    Gender? gender,
  }) async {
    lastSavedGender = gender;
    final set = sets.singleWhere((s) => s.setId == setId);
    return MeasurementSet(
      setId: setId,
      name: set.name,
      gender: gender,
      current: set.current,
      versions: const [],
      createdAtUtc: set.updatedAtUtc,
      updatedAtUtc: set.updatedAtUtc,
    );
  }

  @override
  Future<List<MeasurementSetSummary>> getSets() async => sets;

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _MemoryAddressesStore implements LastAddressesStore {
  SavedCheckoutAddresses saved;

  _MemoryAddressesStore(this.saved);

  @override
  Future<SavedCheckoutAddresses> load() async => saved;

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {
    saved = addresses;
  }
}

class _FakeCheckoutRepository implements CheckoutRepository {
  Object? quoteError;
  Object? placeError;
  PlaceOrderRequest? lastQuoteRequest;
  PlaceOrderRequest? lastPlaceRequest;
  final List<DeliveryMethod> quotedMethods = [];

  _FakeCheckoutRepository({
    this.quoteError,
    this.placeError,
  });

  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) async {
    lastQuoteRequest = request;
    quotedMethods.add(request.deliveryMethod);
    if (quoteError != null) {
      throw quoteError!;
    }
    return _sampleCharges();
  }

  @override
  Future<FreeTripsBalance> getFreeTrips() async => const FreeTripsBalance(
        monthlyAllowance: 2,
        monthlyUsed: 0,
        monthlyLeft: 2,
        grantedLeft: 0,
        totalLeft: 2,
        grants: [],
      );

  @override
  Future<List<AvailableRider>> getAvailableRiders({String? city}) async =>
      const [];

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    lastPlaceRequest = request;
    if (placeError != null) {
      throw placeError!;
    }
    return _sampleOrderDetail(
      status: OrderStatus.placed,
      deliveryMethod: request.deliveryMethod,
      notes: request.notes,
    );
  }
}

class _FakeCustomerOrdersRepository implements CustomerOrdersRepository {
  CustomerOrderDetail detail;
  OrderTimeline timeline;
  final List<PaymentResult> paymentResponses;
  int paymentPollCount = 0;
  int detailLoadCount = 0;

  _FakeCustomerOrdersRepository({
    required this.detail,
    required this.timeline,
    this.paymentResponses = const [],
  });

  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  Future<CustomerOrderDetail> getOrderDetail(String orderId) async {
    detailLoadCount++;
    return detail;
  }

  @override
  Future<OrderTimeline> getOrderTimeline(String orderId) async => timeline;

  @override
  Future<OrderTracking> getOrderTracking(String orderId) async => OrderTracking(
        orderId: orderId,
        orderStatus: detail.status.apiValue,
        trips: const [],
      );

  @override
  Future<OrderTimeline> confirmReceipt(String orderId) async => timeline;

  @override
  Future<void> createSupportTicket({
    required String orderId,
    required String subject,
    required String description,
  }) async {}

  @override
  Future<HandoverPinSetting> getHandoverPinSetting() async =>
      const HandoverPinSetting(requirePin: true);

  @override
  Future<HandoverPinSetting> updateHandoverPinSetting({
    required bool requirePin,
  }) async =>
      HandoverPinSetting(requirePin: requirePin);

  @override
  Future<OrderTimeline> transitionOrder({
    required String orderId,
    required OrderTransitionRequest request,
  }) async {
    timeline = OrderTimeline(
      orderId: orderId,
      title: timeline.title,
      status: request.to,
      priceMinor: timeline.priceMinor,
      currency: timeline.currency,
      requiresMaterialPickup: timeline.requiresMaterialPickup,
      nextActions: const [],
      events: timeline.events,
    );
    detail = detail.withTimeline(timeline);
    return timeline;
  }

  @override
  Future<PaymentCheckout> startPayment(String orderId) async {
    return const PaymentCheckout(
      paymentId: 'pay-1',
      reference: 'TF-REF-1',
      provider: 'paystack',
      authorizationUrl: 'https://checkout.paystack.com/test',
      amountMinor: 5200000,
      currency: 'NGN',
    );
  }

  @override
  Future<PaymentResult> getPayment(String reference) async {
    final index = paymentPollCount < paymentResponses.length
        ? paymentPollCount
        : paymentResponses.length - 1;
    paymentPollCount++;
    final result = paymentResponses[index];
    if (result.isSucceeded) {
      timeline = OrderTimeline(
        orderId: detail.orderId,
        title: detail.title,
        status: OrderStatus.paid,
        priceMinor: detail.priceMinor,
        currency: detail.currency,
        requiresMaterialPickup: detail.requiresMaterialPickup,
        nextActions: const [],
        events: detail.events,
      );
      detail = detail.withTimeline(timeline);
    }
    return result;
  }

  @override
  Future<OrderTimeline> answerExtension({
    required String orderId,
    required bool accept,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderTracking> rescheduleTrip({
    required String orderId,
    DateTime? startAtUtc,
  }) =>
      throw UnimplementedError();

  @override
  Future<OrderClaimResult> fileClaim({
    required String orderId,
    required OrderClaimRequest request,
  }) =>
      throw UnimplementedError();
}

DesignDetail _sampleDesign() => const DesignDetail(
      designId: 'des-1',
      tailorId: 't-1',
      tailorBusinessName: 'Aso Oke Atelier',
      tailorCity: 'Lagos',
      tailorCountryCode: 'NG',
      title: 'Royal Oxblood Agbada',
      category: DesignCategory.agbada,
      priceMinor: 4500000,
      currency: 'NGN',
      turnaroundDays: 7,
      completedOrders: 12,
      ratingCount: 5,
      isAvailable: true,
      photos: [],
    );

MeasurementSetSummary _sampleMeasurementSet({
  bool isEstimate = true,
  Gender? gender = Gender.male,
}) =>
    MeasurementSetSummary(
      setId: 'set-1',
      name: 'My Scan Fit',
      gender: gender,
      versionCount: 1,
      updatedAtUtc: DateTime.utc(2026, 12, 10),
      current: MeasurementVersion(
        versionId: 'ver-1',
        setId: 'set-1',
        number: 1,
        source: isEstimate ? MeasurementSource.scan : MeasurementSource.manual,
        isEstimate: isEstimate,
        values: const MeasurementValues(chestCm: 100, waistCm: 84),
        createdAtUtc: DateTime.utc(2026, 12, 10),
      ),
    );

OrderAddress _prefilledAddress() => const OrderAddress(
      line: '18 Berkley Street',
      city: 'Lagos',
      region: 'Lagos',
      countryCode: 'NG',
      phoneNumber: '+2348012345678',
      latitude: 6.4791,
      longitude: 3.3821,
    );

OrderCharges _sampleCharges() => const OrderCharges(
      lines: [
        OrderChargeLine(
          kind: OrderChargeLineKind.garment,
          amountMinor: 4500000,
          taxMinor: 314000,
        ),
        OrderChargeLine(
          kind: OrderChargeLineKind.delivery,
          amountMinor: 350000,
          taxMinor: 24400,
        ),
        OrderChargeLine(
          kind: OrderChargeLineKind.serviceFee,
          amountMinor: 250000,
          taxMinor: 17400,
        ),
        OrderChargeLine(
          kind: OrderChargeLineKind.deliveryExtras,
          amountMinor: 100000,
          taxMinor: 0,
        ),
      ],
      totalMinor: 5200000,
      taxMinor: 355800,
      currency: 'NGN',
      deliveryLegs: 2,
      tax: OrderTaxSummary(name: 'VAT', countryCode: 'NG', rateBps: 750),
      delivery: OrderDelivery(
        method: DeliveryMethod.delivery,
        express: false,
        totalMinor: 350000,
        extrasBufferMinor: 100000,
        extrasPolicy: 'Held as a deposit and refunded if unused.',
        trips: [
          OrderDeliveryTrip(
            kind: CheckoutTripKind.materialPickup,
            distanceMeters: 4500,
            durationSeconds: 900,
            baseMinor: 0,
            distanceFeeMinor: 0,
            handlingMinor: 0,
            expressMinor: 0,
            longDistanceMinor: 0,
            totalMinor: 0,
            freeTrip: FreeTripSource.monthly,
          ),
          OrderDeliveryTrip(
            kind: CheckoutTripKind.delivery,
            distanceMeters: 6200,
            durationSeconds: 1100,
            baseMinor: 150000,
            distanceFeeMinor: 200000,
            handlingMinor: 0,
            expressMinor: 0,
            longDistanceMinor: 0,
            totalMinor: 350000,
          ),
        ],
      ),
    );

CustomerOrderDetail _sampleOrderDetail({
  OrderStatus status = OrderStatus.accepted,
  DeliveryMethod deliveryMethod = DeliveryMethod.delivery,
  String? notes,
  List<OrderStatus> nextActions = const [OrderStatus.cancelled],
}) =>
    CustomerOrderDetail(
      orderId: 'ord-1',
      designId: 'des-1',
      tailorId: 't-1',
      title: 'Royal Oxblood Agbada',
      status: status,
      group: OrderGroup.inProgress,
      priceMinor: 4500000,
      currency: 'NGN',
      requiresMaterialPickup: deliveryMethod == DeliveryMethod.delivery,
      deliveryMethod: deliveryMethod,
      placedAtUtc: DateTime.utc(2026, 12, 12, 10),
      notes: notes,
      deliveryAddress: _prefilledAddress(),
      materialPickupAddress: deliveryMethod == DeliveryMethod.delivery
          ? _prefilledAddress()
          : null,
      charges: _sampleCharges(),
      cancellationTermsAcceptedAtUtc: DateTime.utc(2026, 12, 12, 10),
      nextActions: nextActions,
      events: const [],
    );

OrderTimeline _sampleTimeline({
  OrderStatus status = OrderStatus.accepted,
  List<OrderStatus> nextActions = const [OrderStatus.cancelled],
}) =>
    OrderTimeline(
      orderId: 'ord-1',
      title: 'Royal Oxblood Agbada',
      status: status,
      priceMinor: 4500000,
      currency: 'NGN',
      requiresMaterialPickup: true,
      nextActions: nextActions,
      events: const [],
    );

Widget _buildCheckoutHarness({
  required _FakeCheckoutRepository checkoutRepo,
  _FakeMeasurementRepository? measurementRepo,
  _MemoryAddressesStore? store,
  UserProfile? account,
}) {
  return ProviderScope(
    overrides: [
      appConfigProvider.overrideWithValue(
        const AppConfig(apiBaseUrl: 'https://api.example'),
      ),
      checkoutRepositoryProvider.overrideWithValue(checkoutRepo),
      measurementRepositoryProvider.overrideWithValue(
        measurementRepo ??
            _FakeMeasurementRepository([_sampleMeasurementSet()]),
      ),
      lastAddressesStoreProvider.overrideWithValue(
        store ??
            _MemoryAddressesStore(
              SavedCheckoutAddresses(
                deliveryAddress: _prefilledAddress(),
                materialPickupAddress: _prefilledAddress(),
                sameAsDelivery: true,
              ),
            ),
      ),
      myUserProfileProvider.overrideWith(
        (ref) async => account ?? (throw const UnknownFailure()),
      ),
      quoteDebounceDurationProvider.overrideWithValue(Duration.zero),
      defaultCountryCodeProvider.overrideWithValue('NG'),
    ],
    child: MaterialApp(home: NewOrderPage(design: _sampleDesign())),
  );
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  // Tall enough to show the whole page: a scroll that starts on the address map
  // moves the map instead.
  void useTallScreen(WidgetTester tester) {
    tester.view.physicalSize = const Size(2400, 9000);
    addTearDown(tester.view.reset);
  }

  Future<void> acceptTermsAndPlace(WidgetTester tester) async {
    final terms = find.byKey(const Key('cancellation-terms-accept'));
    await scrollPastMapTo(tester, terms);
    await tester.ensureVisible(terms);
    await tester.pumpAndSettle();
    if (!tester.widget<CheckboxListTile>(terms).value!) {
      await tester.tap(terms);
      await tester.pumpAndSettle();
    }
    final place = find.byKey(const Key('place_order_button'));
    await scrollPastMapTo(tester, place);
    await tester.ensureVisible(place);
    await tester.pumpAndSettle();
    await tester.tap(place);
    await tester.pumpAndSettle();
  }

  group('Phone number and gender at checkout', () {
    testWidgets('A number typed the local way is sent with the country code',
        (tester) async {
      useTallScreen(tester);
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      final phone = find.byKey(const Key('delivery_address_phone_field'));
      await scrollPastMapTo(tester, phone);
      expect(
        find.descendant(of: phone, matching: find.text('8012345678')),
        findsOneWidget,
      );
      await tester.enterText(phone, '0803 123 4567');
      await tester.pumpAndSettle();

      await acceptTermsAndPlace(tester);
      expect(
        repo.lastPlaceRequest!.deliveryAddress.phoneNumber,
        '+2348031234567',
      );
    });

    testWidgets('A number that is too short is refused with an example',
        (tester) async {
      useTallScreen(tester);
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      final phone = find.byKey(const Key('delivery_address_phone_field'));
      await scrollPastMapTo(tester, phone);
      await tester.enterText(phone, '08');
      await acceptTermsAndPlace(tester);

      expect(repo.lastPlaceRequest, isNull);
      expect(
        find.text(
          'Enter a valid phone number for delivery address, for example 0803 123 4567.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('An empty phone is filled in from the account', (tester) async {
      useTallScreen(tester);
      final repo = _FakeCheckoutRepository();
      final address = _prefilledAddress().copyWith(phoneNumber: '');
      await tester.pumpWidget(
        _buildCheckoutHarness(
          checkoutRepo: repo,
          measurementRepo:
              _FakeMeasurementRepository([_sampleMeasurementSet(gender: null)]),
          store: _MemoryAddressesStore(
            SavedCheckoutAddresses(
              deliveryAddress: address,
              materialPickupAddress: address,
              sameAsDelivery: true,
            ),
          ),
          account: UserProfile(
            userId: 'USR-1',
            email: 'ada@tailorfit.test',
            fullName: 'Ada',
            role: 'Customer',
            phoneNumber: '+2348099999999',
            gender: Gender.female,
            createdAtUtc: DateTime.utc(2026, 12, 1),
          ),
        ),
      );
      await tester.pumpAndSettle();

      // The customer's own profile uses the account's gender: nothing to ask.
      expect(find.text('Me · Female'), findsOneWidget);
      expect(find.byKey(const Key('missing_gender_set-1')), findsNothing);

      await acceptTermsAndPlace(tester);
      expect(
        repo.lastPlaceRequest!.deliveryAddress.phoneNumber,
        '+2348099999999',
      );
    });

    testWidgets('An older profile must get a gender before the order is placed',
        (tester) async {
      useTallScreen(tester);
      final repo = _FakeCheckoutRepository();
      final measurements =
          _FakeMeasurementRepository([_sampleMeasurementSet(gender: null)]);
      await tester.pumpWidget(
        _buildCheckoutHarness(
          checkoutRepo: repo,
          measurementRepo: measurements,
        ),
      );
      await tester.pumpAndSettle();

      await acceptTermsAndPlace(tester);
      expect(repo.lastPlaceRequest, isNull);
      expect(
        find.text('Choose male or female for "My Scan Fit" in step 1.'),
        findsOneWidget,
      );

      final male = find.byKey(const Key('missing_gender_Male'));
      await scrollPastMapTo(tester, male, step: -250);
      await tester.ensureVisible(male);
      await tester.pumpAndSettle();
      await tester.tap(male);
      await tester.pumpAndSettle();
      expect(measurements.lastSavedGender, Gender.male);
      expect(find.text('Me · Male'), findsOneWidget);
      expect(find.byKey(const Key('missing_gender_set-1')), findsNothing);

      await acceptTermsAndPlace(tester);
      expect(repo.lastPlaceRequest, isNotNull);
    });
  });

  group('NewOrderPage widget tests', () {
    testWidgets('Garment lengths are picked as a style and sent with the order',
        (tester) async {
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      Future<void> tapChip(String key) async {
        final chip = find.byKey(Key(key));
        await scrollPastMapTo(tester, chip, step: 200);
        await tester.ensureVisible(chip);
        await tester.pumpAndSettle();
        await tester.tap(chip);
        await tester.pumpAndSettle();
      }

      expect(find.byKey(const Key('trouser_hem_Waist')), findsNothing);
      await tapChip('top_hem_MidThigh');
      await tapChip('trouser_hem_Floor');
      await tapChip('trouser_hem_AsDesign');

      await scrollPastMapTo(tester, find.byKey(const Key('place_order_button')));
      await tester.tap(find.byKey(const Key('cancellation-terms-accept')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('place_order_button')));
      await tester.pumpAndSettle();

      final sent = repo.lastPlaceRequest!.toJson();
      expect(sent['topHem'], 'MidThigh');
      expect(sent.containsKey('trouserHem'), isFalse);
    });

    testWidgets(
        'Place order stays disabled until cancellation-terms-accept is ticked and sends acceptCancellationTerms true',
        (tester) async {
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      // Estimate badge & copy shown on scan measurement set
      expect(find.byType(EstimateBadge), findsOneWidget);
      expect(
        find.text(
          'Estimate from a body scan. Your tailor will check at fitting.',
        ),
        findsOneWidget,
      );

      final placeButtonFinder = find.byKey(const Key('place_order_button'));
      await scrollPastMapTo(tester, placeButtonFinder);

      // Unticked by default -> Place order button is disabled
      final checkbox = tester.widget<CheckboxListTile>(
        find.byKey(const Key('cancellation-terms-accept')),
      );
      expect(checkbox.value, isFalse);
      final buttonBefore = tester.widget<ElevatedButton>(
        find.descendant(
          of: placeButtonFinder,
          matching: find.byType(ElevatedButton),
        ),
      );
      expect(buttonBefore.onPressed, isNull);

      // Tick checkbox -> button enables and submits acceptCancellationTerms: true
      await tester.tap(find.byKey(const Key('cancellation-terms-accept')));
      await tester.pumpAndSettle();

      await tester.tap(placeButtonFinder);
      await tester.pumpAndSettle();

      expect(repo.lastPlaceRequest, isNotNull);
      expect(repo.lastPlaceRequest!.acceptCancellationTerms, isTrue);
      expect(repo.lastPlaceRequest!.notes, isNull);
      expect(
        find.textContaining(
          "Order sent to Aso Oke Atelier. We'll tell you when they accept, then you can pay. You haven't been charged.",
        ),
        findsOneWidget,
      );
    });

    testWidgets(
        'Note counter tracks characters up to 1000 and blank note is sent as null',
        (tester) async {
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      final noteField = find.byKey(const Key('tailor_note_field'));
      await scrollPastMapTo(tester, noteField);
      expect(find.text('0/1000'), findsOneWidget);
      expect(
        find.text('Only your tailor sees this. Riders never do.'),
        findsOneWidget,
      );

      await tester.enterText(noteField, 'a' * 1050);
      await tester.pumpAndSettle();
      expect(find.text('1000/1000'), findsOneWidget);

      // Clear with spaces only -> sent as null
      await tester.enterText(noteField, '    ');
      await tester.pumpAndSettle();

      await scrollPastMapTo(tester, find.byKey(const Key('place_order_button')));
      await tester.tap(find.byKey(const Key('cancellation-terms-accept')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('place_order_button')));
      await tester.pumpAndSettle();

      expect(repo.lastPlaceRequest?.toJson()['notes'], isNull);
    });

    testWidgets('SelfPickup hides pickup address and express switch',
        (tester) async {
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      // Delivery shows express switch & same-as-delivery checkbox
      await scrollPastMapTo(tester, find.byKey(const Key('express_delivery_switch')));
      expect(
        find.byKey(const Key('same_pickup_as_delivery_checkbox')),
        findsOneWidget,
      );
      expect(find.byKey(const Key('express_delivery_switch')), findsOneWidget);

      // Switch to SelfPickup
      await scrollPastMapTo(tester, find.byKey(const Key('delivery_method_self_pickup')), step: -250);
      await tester.tap(find.byKey(const Key('delivery_method_self_pickup')));
      await tester.pumpAndSettle();

      expect(
        find.byKey(const Key('same_pickup_as_delivery_checkbox')),
        findsNothing,
      );
      expect(find.byKey(const Key('express_delivery_switch')), findsNothing);
      expect(
        find.text(
          'You bring your fabric to the tailor and collect the garment there. No delivery fee.',
        ),
        findsOneWidget,
      );
    });

    testWidgets(
        'Quote shows VAT-inclusive note, refundable delivery buffer, free trips, and 503 switch to collection',
        (tester) async {
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      await scrollPastMapTo(tester, find.byKey(const Key('charges_total_amount')));
      expect(
        find.textContaining('You have 2 free trips'),
        findsOneWidget,
      );
      expect(find.text('Refundable delivery buffer'), findsOneWidget);
      expect(
        find.text('Held as a deposit and refunded if unused.'),
        findsOneWidget,
      );
      expect(find.text('Free (Monthly)'), findsOneWidget);
      expect(find.text('Fabric pickup • 4.5 km'), findsOneWidget);
      expect(find.text('₦52,000'), findsOneWidget);
      expect(find.text('Includes VAT ₦3,558'), findsOneWidget);

      // 503 quote offers switch to SelfPickup
      final repo503 = _FakeCheckoutRepository(
        quoteError: const ServerFailure(
          CheckoutRemoteDatasource.deliveryPricingUnavailableMessage,
          503,
        ),
      );
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo503));
      await tester.pumpAndSettle();

      final switchBtn = find.byKey(const Key('switch_to_self_pickup_button'));
      await scrollPastMapTo(tester, switchBtn);
      expect(find.text('Collect from the tailor instead'), findsOneWidget);

      repo503.quoteError = null;
      await tester.tap(switchBtn);
      await tester.pumpAndSettle();

      expect(repo503.quotedMethods.last, DeliveryMethod.selfPickup);
    });

    testWidgets('Place order 409 shows waiting orders message', (tester) async {
      final repo = _FakeCheckoutRepository(
        placeError: const ConflictFailure(
          CheckoutRemoteDatasource.tooManyWaitingOrdersMessage,
        ),
      );
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      await scrollPastMapTo(tester, find.byKey(const Key('place_order_button')));
      await tester.tap(find.byKey(const Key('cancellation-terms-accept')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('place_order_button')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          'You have too many orders waiting. Pay for or cancel one first.',
        ),
        findsOneWidget,
      );
    });

    testWidgets('clearing delivery city clears the stale quote from screen',
        (tester) async {
      final repo = _FakeCheckoutRepository();
      await tester.pumpWidget(_buildCheckoutHarness(checkoutRepo: repo));
      await tester.pumpAndSettle();

      await scrollPastMapTo(tester, find.byKey(const Key('charges_total_amount')));
      expect(find.text('₦52,000'), findsOneWidget);

      // Clear delivery city -> quote must be cleared instead of showing stale price
      final cityField = find.byKey(const Key('delivery_address_city_field'));
      await scrollPastMapTo(tester, cityField, step: -250);
      await tester.enterText(cityField, '');
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('charges_total_amount')), findsNothing);
    });
  });

  group('CustomerOrderDetailPage payment polling tests', () {
    Widget buildDetailHarness(_FakeCustomerOrdersRepository repo) {
      return ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(
              apiBaseUrl: 'https://api.example',
              paymentCallbackUrl: 'https://tailorfit.ng/payments/callback',
            ),
          ),
          customerOrdersRepositoryProvider.overrideWithValue(repo),
          paymentPollIntervalProvider
              .overrideWithValue(const Duration(milliseconds: 5)),
          paymentPollMaxDurationProvider
              .overrideWithValue(const Duration(milliseconds: 12)),
          paystackCheckoutLauncherProvider.overrideWithValue(
            (context,
                {required authorizationUrl, required callbackUrl}) async {},
          ),
        ],
        child: const MaterialApp(
          home: CustomerOrderDetailPage(orderId: 'ord-1'),
        ),
      );
    }

    testWidgets('polls payment until Succeeded and reloads order to Paid',
        (tester) async {
      final repo = _FakeCustomerOrdersRepository(
        detail: _sampleOrderDetail(status: OrderStatus.accepted),
        timeline: _sampleTimeline(status: OrderStatus.accepted),
        paymentResponses: [
          PaymentResult(
            paymentId: 'pay-1',
            orderId: 'ord-1',
            reference: 'TF-REF-1',
            provider: 'paystack',
            status: PaymentStatus.pending,
            amountMinor: 5200000,
            currency: 'NGN',
            createdAtUtc: DateTime.utc(2026, 12, 12, 10),
          ),
          PaymentResult(
            paymentId: 'pay-1',
            orderId: 'ord-1',
            reference: 'TF-REF-1',
            provider: 'paystack',
            status: PaymentStatus.succeeded,
            amountMinor: 5200000,
            currency: 'NGN',
            createdAtUtc: DateTime.utc(2026, 12, 12, 10),
            paidAtUtc: DateTime.utc(2026, 12, 12, 10, 1),
          ),
        ],
      );

      await tester.pumpWidget(buildDetailHarness(repo));
      await tester.pumpAndSettle();

      expect(find.text('Pay ₦52,000'), findsOneWidget);
      await tester.tap(find.byKey(const Key('pay_order_button')));
      await tester.pumpAndSettle();

      expect(repo.paymentPollCount, 2);
      expect(
        find.text(
          "Payment received. We're holding it safely until you have your garment.",
        ),
        findsOneWidget,
      );
      expect(find.text('Paid'), findsAtLeastNWidgets(1));
    });

    testWidgets('shows failureReason and Try again when payment fails',
        (tester) async {
      final repo = _FakeCustomerOrdersRepository(
        detail: _sampleOrderDetail(status: OrderStatus.accepted),
        timeline: _sampleTimeline(status: OrderStatus.accepted),
        paymentResponses: [
          PaymentResult(
            paymentId: 'pay-1',
            orderId: 'ord-1',
            reference: 'TF-REF-1',
            provider: 'paystack',
            status: PaymentStatus.failed,
            amountMinor: 5200000,
            currency: 'NGN',
            failureReason: 'Insufficient funds on card.',
            createdAtUtc: DateTime.utc(2026, 12, 12, 10),
          ),
        ],
      );

      await tester.pumpWidget(buildDetailHarness(repo));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('pay_order_button')));
      await tester.pumpAndSettle();

      expect(find.text('Insufficient funds on card.'), findsOneWidget);
      expect(find.text('Try again'), findsOneWidget);
    });

    testWidgets('shows timeout message and Check again when still Pending',
        (tester) async {
      final repo = _FakeCustomerOrdersRepository(
        detail: _sampleOrderDetail(status: OrderStatus.accepted),
        timeline: _sampleTimeline(status: OrderStatus.accepted),
        paymentResponses: [
          PaymentResult(
            paymentId: 'pay-1',
            orderId: 'ord-1',
            reference: 'TF-REF-1',
            provider: 'paystack',
            status: PaymentStatus.pending,
            amountMinor: 5200000,
            currency: 'NGN',
            createdAtUtc: DateTime.utc(2026, 12, 12, 10),
          ),
        ],
      );

      await tester.pumpWidget(buildDetailHarness(repo));
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('pay_order_button')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          "We're still waiting for Paystack. We'll notify you when it's confirmed.",
        ),
        findsOneWidget,
      );
      expect(
        find.byKey(const Key('check_payment_again_button')),
        findsOneWidget,
      );
    });

    testWidgets(
        'reloads only for new notifications matching this orderId, never on mark-read or other orders',
        (tester) async {
      final notificationsRepo = _FakeNotificationsRepo([
        AppNotification(
          id: 'n-existing-1',
          title: 'Order accepted',
          body: 'Already seen',
          targetRole: 'Customer',
          isDirect: true,
          read: false,
          createdAtUtc: DateTime.utc(2026, 12, 12, 9),
          orderId: 'ord-1',
        ),
        AppNotification(
          id: 'n-existing-2',
          title: 'Payment received',
          body: 'Already seen 2',
          targetRole: 'Customer',
          isDirect: true,
          read: false,
          createdAtUtc: DateTime.utc(2026, 12, 12, 9, 5),
          orderId: 'ord-1',
        ),
      ]);

      final orderRepo = _FakeCustomerOrdersRepository(
        detail: _sampleOrderDetail(status: OrderStatus.placed),
        timeline: _sampleTimeline(status: OrderStatus.placed),
      );

      final container = ProviderContainer(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
          authControllerProvider.overrideWith(_CustomerAuthController.new),
          notificationsRepositoryProvider.overrideWithValue(notificationsRepo),
          customerOrdersRepositoryProvider.overrideWithValue(orderRepo),
        ],
      );
      addTearDown(container.dispose);

      // Seed existing notifications BEFORE opening the order page
      await container.read(notificationsControllerProvider.notifier).refresh();

      await tester.pumpWidget(
        UncontrolledProviderScope(
          container: container,
          child: const MaterialApp(
            home: CustomerOrderDetailPage(orderId: 'ord-1'),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(orderRepo.detailLoadCount, 1);

      // Marking an existing notification read must NOT reload the order
      await container
          .read(notificationsControllerProvider.notifier)
          .markRead('n-existing-1');
      await tester.pumpAndSettle();
      expect(orderRepo.detailLoadCount, 1);

      // New notification for a different order must NOT reload ord-1
      notificationsRepo.items = [
        AppNotification(
          id: 'n-other-order',
          title: 'Order accepted',
          body: 'Different order',
          targetRole: 'Customer',
          isDirect: true,
          read: false,
          createdAtUtc: DateTime.utc(2026, 12, 12, 10),
          orderId: 'ord-999',
        ),
        ...notificationsRepo.items,
      ];
      await container.read(notificationsControllerProvider.notifier).refresh();
      await tester.pumpAndSettle();
      expect(orderRepo.detailLoadCount, 1);

      // New notification for ord-1 reloads exactly once
      notificationsRepo.items = [
        AppNotification(
          id: 'n-this-order',
          title: 'Order accepted',
          body: 'Accepted!',
          targetRole: 'Customer',
          isDirect: true,
          read: false,
          createdAtUtc: DateTime.utc(2026, 12, 12, 10, 5),
          orderId: 'ord-1',
        ),
        ...notificationsRepo.items,
      ];
      await container.read(notificationsControllerProvider.notifier).refresh();
      await tester.pumpAndSettle();
      expect(orderRepo.detailLoadCount, 2);
    });
  });
}

class _CustomerAuthController extends AuthController {
  @override
  AuthState build() {
    return AuthState(
      status: AuthStatus.authenticated,
      session: AuthSession(
        userId: 'cust-1',
        email: 'customer@example.com',
        role: UserRole.customer,
        accessToken: 'tok',
        refreshToken: 'ref',
        accessTokenExpiresAtUtc: DateTime.utc(2027),
      ),
    );
  }
}

class _FakeNotificationsRepo implements NotificationsRepository {
  List<AppNotification> items;

  _FakeNotificationsRepo(this.items);

  @override
  Future<List<AppNotification>> listMine() async => items;

  @override
  Future<void> markRead(String notificationId) async {
    items = [
      for (final item in items)
        item.id == notificationId ? item.copyWith(read: true) : item,
    ];
  }

  @override
  Future<int> markAllRead() async {
    items = [for (final item in items) item.copyWith(read: true)];
    return items.length;
  }
}
