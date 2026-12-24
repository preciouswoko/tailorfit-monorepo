import 'package:dio/dio.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/config/app_config.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/checkout/data/datasources/checkout_remote_datasource.dart';
import 'package:tailorfit_mobile/features/checkout/data/repositories/checkout_repository_impl.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/place_order_request_builder.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/pages/new_order_page.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _FakeMeasurementRepo implements MeasurementRepository {
  @override
  Future<List<MeasurementSetSummary>> getSets() async => [
        MeasurementSetSummary(
          setId: 'SET-1',
          name: 'My measurements',
          gender: Gender.female,
          updatedAtUtc: DateTime.utc(2026, 12, 10),
          versionCount: 1,
          current: MeasurementVersion(
            versionId: 'VER-1',
            setId: 'SET-1',
            number: 1,
            source: MeasurementSource.manual,
            isEstimate: false,
            values: const MeasurementValues(chestCm: 98),
            createdAtUtc: DateTime.utc(2026, 12, 10),
          ),
        ),
      ];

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
  final List<AvailableRider> riders;
  PlaceOrderRequest? lastPlacedRequest;
  String? lastRequestedCity;

  _FakeCheckoutRepo({required this.riders});

  @override
  Future<List<AvailableRider>> getAvailableRiders({String? city}) async {
    lastRequestedCity = city;
    return riders;
  }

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
            amountMinor: 4000000,
            taxMinor: 0,
          ),
        ],
        totalMinor: 4000000,
        taxMinor: 0,
        currency: 'NGN',
        deliveryLegs: 2,
      );

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    lastPlacedRequest = request;
    return CustomerOrderDetail(
      orderId: 'ORD-NEW-1',
      designId: request.designId,
      tailorId: 'TLR-1',
      title: 'Royal Agbada',
      status: OrderStatus.placed,
      group: OrderGroup.inProgress,
      priceMinor: 4000000,
      currency: 'NGN',
      requiresMaterialPickup: true,
      deliveryMethod: request.deliveryMethod,
      placedAtUtc: DateTime.utc(2026, 12, 13),
      preferredRiderId: request.preferredRiderId,
      nextActions: const [OrderStatus.cancelled],
      events: const [],
    );
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  const sampleDesign = DesignDetail(
    designId: 'DSN-1',
    tailorId: 'TLR-1',
    tailorBusinessName: 'Lagos Couture',
    tailorCity: 'Lagos',
    tailorCountryCode: 'NG',
    title: 'Royal Agbada',
    category: DesignCategory.agbada,
    priceMinor: 4000000,
    currency: 'NGN',
    turnaroundDays: 7,
    completedOrders: 12,
    ratingCount: 5,
    isAvailable: true,
    photos: [],
  );

  const sampleAddress = OrderAddress(
    line: '10 Admiralty Way',
    city: 'Lagos',
    region: 'Lagos',
    countryCode: 'NG',
    phoneNumber: '+2348012345678',
    latitude: 6.45,
    longitude: 3.39,
  );

  group('PlaceOrderRequestBuilder preferredRiderId', () {
    test('includes preferredRiderId for Delivery orders', () {
      final request = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        designId: 'DSN-1',
        measurementVersionId: 'VER-1',
        deliveryMethod: DeliveryMethod.delivery,
        deliveryAddress: sampleAddress,
        samePickupAsDelivery: true,
        express: false,
        acceptCancellationTerms: true,
        preferredRiderId: ' RDR-TRUSTED ',
      );

      expect(request.preferredRiderId, 'RDR-TRUSTED');
      expect(request.toJson()['preferredRiderId'], 'RDR-TRUSTED');
    });

    test('strips preferredRiderId for SelfPickup orders', () {
      final request = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        designId: 'DSN-1',
        measurementVersionId: 'VER-1',
        deliveryMethod: DeliveryMethod.selfPickup,
        deliveryAddress: sampleAddress,
        samePickupAsDelivery: true,
        express: false,
        acceptCancellationTerms: true,
        preferredRiderId: 'RDR-TRUSTED',
      );

      expect(request.preferredRiderId, isNull);
      expect(request.toJson().containsKey('preferredRiderId'), isFalse);
    });
  });

  group('CheckoutRepositoryImpl.getAvailableRiders', () {
    test('fetches /api/riders/available with optional city query', () async {
      RequestOptions? captured;
      final dio = Dio(BaseOptions(baseUrl: 'https://api.example.com'));
      dio.interceptors.add(
        InterceptorsWrapper(
          onRequest: (options, handler) {
            captured = options;
            handler.resolve(
              Response<List<dynamic>>(
                requestOptions: options,
                statusCode: 200,
                data: [
                  {
                    'riderId': 'RDR-1',
                    'displayName': 'Tunde Trusted',
                    'vehicleType': 'Motorcycle',
                    'city': 'Lagos',
                    'isOnline': true,
                    'completedTripsWithYou': 2,
                  },
                ],
              ),
            );
          },
        ),
      );

      final repo = CheckoutRepositoryImpl(CheckoutRemoteDatasource(dio));
      final riders = await repo.getAvailableRiders(city: 'Lagos');

      expect(captured?.path, '/api/riders/available');
      expect(captured?.queryParameters, {'city': 'Lagos'});
      expect(riders, hasLength(1));
      expect(riders.first.riderId, 'RDR-1');
      expect(riders.first.displayName, 'Tunde Trusted');
      expect(riders.first.isOnline, isTrue);
      expect(riders.first.completedTripsWithYou, 2);
    });
  });

  group('NewOrderPage preferred rider selector', () {
    Widget buildHarness(_FakeCheckoutRepo repo) {
      return ProviderScope(
        overrides: [
          appConfigProvider.overrideWithValue(
            const AppConfig(apiBaseUrl: 'https://api.example'),
          ),
          checkoutRepositoryProvider.overrideWithValue(repo),
          measurementRepositoryProvider
              .overrideWithValue(_FakeMeasurementRepo()),
          lastAddressesStoreProvider.overrideWithValue(_FakeAddressesStore()),
          quoteDebounceDurationProvider.overrideWithValue(Duration.zero),
          defaultCountryCodeProvider.overrideWithValue('NG'),
        ],
        child: MaterialApp(
          theme: AppTheme.light,
          home: const NewOrderPage(design: sampleDesign),
        ),
      );
    }

    testWidgets(
        'lists available riders, allows picking one, and sends preferredRiderId',
        (tester) async {
      final repo = _FakeCheckoutRepo(
        riders: const [
          AvailableRider(
            riderId: 'RDR-TRUSTED',
            displayName: 'Tunde Trusted',
            vehicleType: 'Motorcycle',
            city: 'Lagos',
            isOnline: true,
            completedTripsWithYou: 2,
          ),
          AvailableRider(
            riderId: 'RDR-OFFLINE',
            displayName: 'Chidi Offline',
            vehicleType: 'Car',
            city: 'Lagos',
            isOnline: false,
            completedTripsWithYou: 0,
          ),
        ],
      );

      await tester.pumpWidget(buildHarness(repo));
      await tester.pumpAndSettle();

      expect(repo.lastRequestedCity, 'Lagos');

      final verticalScroll = find.byType(Scrollable).first;
      final sectionFinder = find.byKey(const Key('preferred_rider_section'));
      await tester.scrollUntilVisible(
        sectionFinder,
        250,
        scrollable: verticalScroll,
      );
      await tester.pumpAndSettle();

      expect(find.text('Preferred rider (optional)'), findsOneWidget);
      expect(find.text('Auto-assign nearest'), findsOneWidget);
      expect(find.text('Tunde Trusted'), findsOneWidget);
      expect(find.text('Delivered for you before'), findsOneWidget);
      expect(find.text('Chidi Offline'), findsOneWidget);

      await tester.ensureVisible(
        find.byKey(const Key('preferred_rider_RDR-TRUSTED')),
      );
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('preferred_rider_RDR-TRUSTED')));
      await tester.pumpAndSettle();

      final termsFinder = find.byKey(const Key('cancellation-terms-accept'));
      await tester.scrollUntilVisible(
        termsFinder,
        250,
        scrollable: find.byType(Scrollable).first,
      );
      await tester.ensureVisible(termsFinder);
      await tester.pumpAndSettle();
      await tester.tap(termsFinder);
      await tester.pumpAndSettle();

      final placeBtn = find.byKey(const Key('place_order_button'));
      await tester.ensureVisible(placeBtn);
      await tester.pumpAndSettle();
      await tester.tap(placeBtn);
      await tester.pumpAndSettle();

      expect(repo.lastPlacedRequest?.preferredRiderId, 'RDR-TRUSTED');
    });

    testWidgets(
        'hides preferred rider section on SelfPickup and clears selection',
        (tester) async {
      final repo = _FakeCheckoutRepo(
        riders: const [
          AvailableRider(
            riderId: 'RDR-TRUSTED',
            displayName: 'Tunde Trusted',
            vehicleType: 'Motorcycle',
            city: 'Lagos',
            isOnline: true,
            completedTripsWithYou: 1,
          ),
        ],
      );

      await tester.pumpWidget(buildHarness(repo));
      await tester.pumpAndSettle();

      final verticalScroll = find.byType(Scrollable).first;
      final riderCard = find.byKey(const Key('preferred_rider_RDR-TRUSTED'));
      await tester.scrollUntilVisible(
        riderCard,
        250,
        scrollable: verticalScroll,
      );
      await tester.ensureVisible(riderCard);
      await tester.pumpAndSettle();
      await tester.tap(riderCard);
      await tester.pumpAndSettle();

      // Scroll back up so the SelfPickup ChoiceChip is well clear of the AppBar
      final selfPickupChip =
          find.byKey(const Key('delivery_method_self_pickup'));
      await tester.scrollUntilVisible(
        selfPickupChip,
        -250,
        scrollable: verticalScroll,
      );
      await tester.ensureVisible(selfPickupChip);
      await tester.pumpAndSettle();
      await tester.tap(selfPickupChip);
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('preferred_rider_section')), findsNothing);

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

      expect(repo.lastPlacedRequest?.deliveryMethod, DeliveryMethod.selfPickup);
      expect(repo.lastPlacedRequest?.preferredRiderId, isNull);
    });
  });
}
