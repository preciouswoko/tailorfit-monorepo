import 'dart:typed_data';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';

import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/auth/domain/entities/user_role.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/place_order_request_builder.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/pages/new_order_page.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/custom_requests/domain/entities/custom_request_entities.dart';
import 'package:tailorfit_mobile/features/custom_requests/domain/repositories/custom_request_repository.dart';
import 'package:tailorfit_mobile/features/custom_requests/presentation/pages/create_custom_request_page.dart';
import 'package:tailorfit_mobile/features/custom_requests/presentation/pages/customer_custom_request_detail_page.dart';
import 'package:tailorfit_mobile/features/custom_requests/presentation/pages/tailor_custom_request_detail_page.dart';
import 'package:tailorfit_mobile/features/custom_requests/presentation/pages/tailor_custom_requests_board_page.dart';
import 'package:tailorfit_mobile/features/custom_requests/presentation/state/custom_requests_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/security/domain/services/notification_route_resolver.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/entities/tailor_studio_entities.dart';
import 'package:tailorfit_mobile/features/tailor_studio/domain/services/tailor_media_and_location_service.dart';
import 'package:tailorfit_mobile/features/tailor_studio/presentation/state/tailor_studio_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';
import '../../support/scroll_past_map.dart';

// 1x1 transparent PNG bytes so Image.memory decodes cleanly in widget tests.
final _samplePng = Uint8List.fromList(<int>[
  0x89,
  0x50,
  0x4E,
  0x47,
  0x0D,
  0x0A,
  0x1A,
  0x0A,
  0x00,
  0x00,
  0x00,
  0x0D,
  0x49,
  0x48,
  0x44,
  0x52,
  0x00,
  0x00,
  0x00,
  0x01,
  0x00,
  0x00,
  0x00,
  0x01,
  0x08,
  0x06,
  0x00,
  0x00,
  0x00,
  0x1F,
  0x15,
  0xC4,
  0x89,
  0x00,
  0x00,
  0x00,
  0x0A,
  0x49,
  0x44,
  0x41,
  0x54,
  0x78,
  0x9C,
  0x63,
  0x00,
  0x01,
  0x00,
  0x00,
  0x05,
  0x00,
  0x01,
  0x0D,
  0x0A,
  0x2D,
  0xB4,
  0x00,
  0x00,
  0x00,
  0x00,
  0x49,
  0x45,
  0x4E,
  0x44,
  0xAE,
  0x42,
  0x60,
  0x82,
]);

class _FakeCustomRequestRepository implements CustomRequestRepository {
  CreateCustomRequestInput? lastCreatedInput;
  SubmitCustomQuoteInput? lastSubmittedQuote;
  bool? lastBoardHasMaterialFilter;
  bool? lastBoardQuotedOnlyFilter;
  bool photoUploaded = false;
  bool published = false;
  AppFailure? publishFailure;
  bool throwConflictOnBoard = false;

  CustomRequestDetail? detailToReturn;
  List<TailorCustomRequestItem> boardItems = const [];

  @override
  Future<CustomRequestDetail> createDraft(
      CreateCustomRequestInput input) async {
    lastCreatedInput = input;
    return CustomRequestDetail(
      requestId: 'CRQ-NEW001',
      title: input.title,
      description: input.description,
      category: input.category,
      hasMaterial: input.hasMaterial,
      city: input.city,
      countryCode: input.countryCode,
      neededBy: input.neededBy,
      status: CustomRequestStatus.draft,
      matchedTailorCount: 0,
      photos: const [],
      quotes: const [],
      createdAtUtc: DateTime.utc(2026, 12, 13),
      updatedAtUtc: DateTime.utc(2026, 12, 13),
    );
  }

  @override
  Future<CustomRequestPhotoUploadSlot> requestPhotoUpload({
    required String requestId,
    required String contentType,
  }) async {
    return const CustomRequestPhotoUploadSlot(
      photoId: 'CRP-1',
      uploadUrl: 'https://upload.example/crp-1',
    );
  }

  @override
  Future<void> uploadPhotoBytes({
    required String uploadUrl,
    required Uint8List bytes,
    required String contentType,
  }) async {
    photoUploaded = true;
  }

  @override
  Future<void> deletePhoto({
    required String requestId,
    required String photoId,
  }) async {}

  @override
  Future<PublishCustomRequestResult> publishRequest(String requestId) async {
    if (publishFailure case final failure?) throw failure;
    published = true;
    final detail = CustomRequestDetail(
      requestId: requestId,
      title: lastCreatedInput?.title ?? 'Custom Design',
      description: lastCreatedInput?.description ?? '',
      hasMaterial: lastCreatedInput?.hasMaterial ?? false,
      city: lastCreatedInput?.city ?? 'Lagos',
      countryCode: lastCreatedInput?.countryCode ?? 'NG',
      status: CustomRequestStatus.open,
      matchedTailorCount: 4,
      photos: const [],
      quotes: const [],
      createdAtUtc: DateTime.utc(2026, 12, 13),
      updatedAtUtc: DateTime.utc(2026, 12, 13),
    );
    detailToReturn = detail;
    return PublishCustomRequestResult(
      request: detail,
      searchedRadiusKm: 10,
      widened: false,
    );
  }

  @override
  Future<CustomRequestDetail> closeRequest(String requestId) async {
    return detailToReturn!;
  }

  @override
  Future<CustomRequestPage> listMyRequests({
    String? status,
    int page = 1,
    int pageSize = 20,
  }) async {
    return const CustomRequestPage(
      items: [],
      page: 1,
      pageSize: 20,
      total: 0,
    );
  }

  @override
  Future<CustomRequestDetail> getRequestDetail(String requestId) async {
    return detailToReturn!;
  }

  @override
  Future<TailorCustomRequestBoardPage> listTailorBoard({
    bool? hasMaterial,
    String? category,
    bool quotedOnly = false,
    int page = 1,
    int pageSize = 20,
  }) async {
    lastBoardHasMaterialFilter = hasMaterial;
    lastBoardQuotedOnlyFilter = quotedOnly;
    if (throwConflictOnBoard) {
      throw const ConflictFailure(
        'Verify your tailor studio to browse custom design requests.',
      );
    }
    return TailorCustomRequestBoardPage(
      items: boardItems,
      page: page,
      pageSize: pageSize,
      total: boardItems.length,
    );
  }

  @override
  Future<CustomRequestQuote> submitQuote({
    required String requestId,
    required SubmitCustomQuoteInput input,
  }) async {
    lastSubmittedQuote = input;
    return CustomRequestQuote(
      quoteId: 'CQT-1',
      requestId: requestId,
      tailorId: 'TLR-1',
      tailorBusinessName: 'Royal Needle',
      tailorCity: 'Lagos',
      tailorRatingCount: 12,
      tailorCompletedOrders: 24,
      priceMinor: input.priceMinor,
      currency: 'NGN',
      turnaroundDays: input.turnaroundDays,
      description: input.description,
      status: CustomQuoteStatus.submitted,
      createdAtUtc: DateTime.utc(2026, 12, 13),
      updatedAtUtc: DateTime.utc(2026, 12, 13),
    );
  }

  @override
  Future<void> withdrawQuote(String requestId) async {}
}

class _FakeFilePicker implements StudioFilePickerService {
  @override
  Future<PickedUploadFile?> pickImage({
    required bool fromCamera,
    bool allowWebp = true,
  }) async {
    return PickedUploadFile(
      bytes: _samplePng,
      fileName: 'design.png',
      contentType: 'image/png',
    );
  }

  @override
  Future<PickedUploadFile?> pickVideo({required bool fromCamera}) async => null;

  @override
  Future<PickedUploadFile?> pickKycPdf() async => null;
}

class _FakeLocationService implements ShopLocationService {
  @override
  Future<ShopCoordinates> getCurrentLocation() async =>
      const ShopCoordinates(latitude: 6.45, longitude: 3.39);
}

class _FakeAddressesStore implements LastAddressesStore {
  @override
  Future<SavedCheckoutAddresses> load() async => const SavedCheckoutAddresses();

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {}
}

class _FakeCheckoutRepository implements CheckoutRepository {
  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) async {
    return const OrderCharges(
      lines: [
        OrderChargeLine(
          kind: OrderChargeLineKind.garment,
          amountMinor: 8500000,
          taxMinor: 0,
        ),
      ],
      totalMinor: 8500000,
      taxMinor: 0,
      currency: 'NGN',
      deliveryLegs: 1,
    );
  }

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    throw UnimplementedError();
  }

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
}

class _FakeMeasurementRepository implements MeasurementRepository {
  @override
  Future<List<MeasurementSetSummary>> getSets() async => [
        MeasurementSetSummary(
          setId: 'SET-1',
          name: 'Everyday Fit',
          gender: Gender.female,
          current: MeasurementVersion(
            versionId: 'VER-1',
            setId: 'SET-1',
            number: 1,
            source: MeasurementSource.manual,
            isEstimate: false,
            values: const MeasurementValues(chestCm: 100),
            createdAtUtc: DateTime.utc(2026, 12, 1),
          ),
          versionCount: 1,
          updatedAtUtc: DateTime.utc(2026, 12, 1),
        ),
      ];

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  group('Custom request entities, builder, and notification routing', () {
    test(
        'PlaceOrderRequestBuilder omits materialPickupAddress when hasMaterial is false',
        () {
      const addr = OrderAddress(
        line: '14 Victoria Island',
        city: 'Lagos',
        countryCode: 'NG',
        phoneNumber: '+2348012345678',
        latitude: 6.44,
        longitude: 3.47,
      );

      final req = PlaceOrderRequestBuilder.buildPlaceOrderRequest(
        customQuoteId: 'CQT-123',
        requiresMaterialPickup: false,
        measurementVersionId: 'VER-1',
        deliveryMethod: DeliveryMethod.delivery,
        deliveryAddress: addr,
        samePickupAsDelivery: true,
        express: false,
        acceptCancellationTerms: true,
      );

      final json = req.toJson();
      expect(json['customQuoteId'], 'CQT-123');
      expect(json.containsKey('designId'), isFalse);
      expect(json['materialPickupAddress'], isNull);
    });

    test(
        'NotificationRouteResolver routes custom request notifications by role',
        () {
      expect(
        NotificationRouteResolver.routeForTitle(
          'New quote on your design',
          UserRole.customer,
        ),
        '/customer/custom-requests',
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'New quote on your design',
          UserRole.tailor,
        ),
        isNull,
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'New custom design request',
          UserRole.tailor,
        ),
        '/tailor/custom-requests',
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'New custom design request',
          UserRole.customer,
        ),
        isNull,
      );
      expect(
        NotificationRouteResolver.routeForTitle(
          'Your quote was picked',
          UserRole.tailor,
          orderId: 'ORD-55',
        ),
        '/tailor/orders/ORD-55',
      );
    });
  });

  group('Custom design request widget flows', () {
    for (final failure in const [
      null,
      ConflictFailure('No verified tailor within 50 km.'),
    ]) {
      testWidgets(
          failure == null
              ? 'Customer drops photo, ticks No material, and posts request'
              : 'A request no tailor can take opens as the saved draft',
          (tester) async {
        final fakeRepo = _FakeCustomRequestRepository()
          ..publishFailure = failure;
        final router = GoRouter(
          initialLocation: '/customer/custom-requests/new',
          routes: [
            GoRoute(
              path: '/customer/custom-requests/new',
              builder: (_, __) => const CreateCustomRequestPage(),
            ),
            GoRoute(
              path: '/customer/custom-requests/:id',
              builder: (_, state) => Scaffold(
                body: Text('DETAIL:${state.pathParameters['id']}'),
              ),
            ),
          ],
        );

        await tester.pumpWidget(
          ProviderScope(
            overrides: [
              customRequestRepositoryProvider.overrideWithValue(fakeRepo),
              studioFilePickerServiceProvider
                  .overrideWithValue(_FakeFilePicker()),
              shopLocationServiceProvider
                  .overrideWithValue(_FakeLocationService()),
              lastAddressesStoreProvider
                  .overrideWithValue(_FakeAddressesStore()),
              defaultCountryCodeProvider.overrideWithValue('NG'),
            ],
            child: MaterialApp.router(
              theme: AppTheme.light,
              routerConfig: router,
            ),
          ),
        );
        await tester.pumpAndSettle();

        // Pick a photo.
        await tester.tap(find.byKey(const Key('custom_request_pick_gallery')));
        await tester.pumpAndSettle();

        // Fill title and description.
        await tester.enterText(
          find.byKey(const Key('custom_request_title_field')),
          'Emerald silk gown',
        );
        await tester.enterText(
          find.byKey(const Key('custom_request_description_field')),
          'Floor-length emerald gown with pleated waist and light lining.',
        );

        // Tick No (tailor supplies material).
        await tester.ensureVisible(
          find.byKey(const Key('custom_request_has_material_no')),
        );
        await tester
            .tap(find.byKey(const Key('custom_request_has_material_no')));
        await tester.pumpAndSettle();
        expect(
          find.textContaining('Tailors will include the material cost'),
          findsOneWidget,
        );

        // City + GPS pin.
        await tester.ensureVisible(
          find.byKey(const Key('custom_request_city_field')),
        );
        await tester.enterText(
          find.byKey(const Key('custom_request_city_field')),
          'Lagos',
        );
        await tester.ensureVisible(
          find.byKey(const Key('custom_request_use_gps_button')),
        );
        await tester
            .tap(find.byKey(const Key('custom_request_use_gps_button')));
        await tester.pumpAndSettle();

        // Submit.
        await tester.ensureVisible(
          find.byKey(const Key('custom_request_submit_button')),
        );
        await tester.tap(find.byKey(const Key('custom_request_submit_button')));
        await tester.pumpAndSettle();

        expect(fakeRepo.lastCreatedInput?.title, 'Emerald silk gown');
        expect(fakeRepo.lastCreatedInput?.hasMaterial, isFalse);
        expect(fakeRepo.photoUploaded, isTrue);
        expect(fakeRepo.published, failure == null);
        expect(find.text('DETAIL:CRQ-NEW001'), findsOneWidget);
        if (failure != null) expect(find.text(failure.message), findsOneWidget);
      });
    }

    testWidgets('A draft nobody could take says so and can be sent again',
        (tester) async {
      final fakeRepo = _FakeCustomRequestRepository()
        ..publishFailure =
            const ConflictFailure('No verified tailor within 50 km.');
      fakeRepo.detailToReturn = await fakeRepo.createDraft(
        const CreateCustomRequestInput(
          title: 'Emerald silk gown',
          description: 'Floor-length emerald gown.',
          hasMaterial: false,
          latitude: 6.45,
          longitude: 3.39,
          city: 'Lagos',
          countryCode: 'NG',
        ),
      );
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customRequestRepositoryProvider.overrideWithValue(fakeRepo),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home:
                const CustomerCustomRequestDetailPage(requestId: 'CRQ-NEW001'),
          ),
        ),
      );
      await tester.pumpAndSettle();
      expect(find.text('Not sent to any tailor yet'), findsOneWidget);

      final send = find.byKey(const Key('custom_request_send_button'));
      await tester.ensureVisible(send);
      await tester.tap(send);
      await tester.pumpAndSettle();
      expect(find.text('No verified tailor within 50 km.'), findsOneWidget);

      fakeRepo.publishFailure = null;
      ScaffoldMessenger.of(tester.element(send)).clearSnackBars();
      await tester.pumpAndSettle();
      await tester.tap(send);
      await tester.pumpAndSettle();
      expect(fakeRepo.published, isTrue);
      expect(send, findsNothing);
      expect(find.text('Sent to 4 verified tailors'), findsOneWidget);
    });

    testWidgets('Customer compares quotes and picks a tailor into checkout',
        (tester) async {
      final fakeRepo = _FakeCustomRequestRepository()
        ..detailToReturn = CustomRequestDetail(
          requestId: 'CRQ-1',
          title: 'Royal Velvet Agbada',
          description: 'Navy velvet three-piece agbada with gold trim.',
          hasMaterial: false,
          city: 'Lagos',
          countryCode: 'NG',
          status: CustomRequestStatus.open,
          matchedTailorCount: 2,
          photos: const [],
          quotes: [
            CustomRequestQuote(
              quoteId: 'CQT-1',
              requestId: 'CRQ-1',
              tailorId: 'TLR-1',
              tailorBusinessName: 'Royal Needle',
              tailorCity: 'Lagos',
              tailorAverageRating: 4.9,
              tailorRatingCount: 15,
              tailorCompletedOrders: 40,
              distanceKm: 2.3,
              priceMinor: 9500000,
              currency: 'NGN',
              turnaroundDays: 7,
              description: 'Plush velvet included, hand embroidery.',
              status: CustomQuoteStatus.submitted,
              createdAtUtc: DateTime.utc(2026, 12, 13),
              updatedAtUtc: DateTime.utc(2026, 12, 13),
            ),
            CustomRequestQuote(
              quoteId: 'CQT-2',
              requestId: 'CRQ-1',
              tailorId: 'TLR-2',
              tailorBusinessName: 'Zaria Couture',
              tailorCity: 'Lagos',
              tailorRatingCount: 8,
              tailorCompletedOrders: 18,
              distanceKm: 4.1,
              priceMinor: 11000000,
              currency: 'NGN',
              turnaroundDays: 5,
              description: 'Express turnaround with silk lining.',
              status: CustomQuoteStatus.submitted,
              createdAtUtc: DateTime.utc(2026, 12, 13),
              updatedAtUtc: DateTime.utc(2026, 12, 13),
            ),
          ],
          createdAtUtc: DateTime.utc(2026, 12, 13),
          updatedAtUtc: DateTime.utc(2026, 12, 13),
        );

      CustomQuoteCheckoutArgs? receivedArgs;
      final router = GoRouter(
        initialLocation: '/customer/custom-requests/CRQ-1',
        routes: [
          GoRoute(
            path: '/customer/custom-requests/:id',
            builder: (_, state) => CustomerCustomRequestDetailPage(
              requestId: state.pathParameters['id']!,
            ),
          ),
          GoRoute(
            path: '/customer/orders/new',
            builder: (_, state) {
              receivedArgs = state.extra as CustomQuoteCheckoutArgs?;
              return const Scaffold(body: Text('CHECKOUT_OPENED'));
            },
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customRequestRepositoryProvider.overrideWithValue(fakeRepo),
          ],
          child: MaterialApp.router(
            theme: AppTheme.light,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Royal Needle'), findsOneWidget);
      expect(find.text('Zaria Couture'), findsOneWidget);
      expect(find.text('Ready in 7 days'), findsOneWidget);
      expect(find.text('Ready in 5 days'), findsOneWidget);

      await tester.ensureVisible(
        find.byKey(const Key('pick_quote_button_CQT-1')),
      );
      await tester.tap(find.byKey(const Key('pick_quote_button_CQT-1')));
      await tester.pumpAndSettle();

      expect(find.text('CHECKOUT_OPENED'), findsOneWidget);
      expect(receivedArgs?.customQuoteId, 'CQT-1');
      expect(receivedArgs?.hasMaterial, isFalse);
      expect(receivedArgs?.priceMinor, 9500000);
    });

    testWidgets('Tailor board filters and tailor submits a quote in kobo',
        (tester) async {
      final fakeRepo = _FakeCustomRequestRepository()
        ..boardItems = [
          TailorCustomRequestItem(
            requestId: 'CRQ-2',
            title: 'Bespoke Two-Piece',
            description: 'Tailored linen suit with horn buttons.',
            hasMaterial: false,
            city: 'Lagos',
            countryCode: 'NG',
            distanceKm: 3.2,
            status: CustomRequestStatus.open,
            photoCount: 2,
            hasQuoted: false,
            publishedAtUtc: DateTime.utc(2026, 12, 13),
          ),
        ]
        ..detailToReturn = CustomRequestDetail(
          requestId: 'CRQ-2',
          title: 'Bespoke Two-Piece',
          description: 'Tailored linen suit with horn buttons.',
          hasMaterial: false,
          city: 'Lagos',
          countryCode: 'NG',
          status: CustomRequestStatus.open,
          matchedTailorCount: 3,
          distanceKm: 3.2,
          photos: const [],
          quotes: const [],
          createdAtUtc: DateTime.utc(2026, 12, 13),
          updatedAtUtc: DateTime.utc(2026, 12, 13),
        );

      final router = GoRouter(
        initialLocation: '/tailor/custom-requests',
        routes: [
          GoRoute(
            path: '/tailor/custom-requests',
            builder: (_, __) => const TailorCustomRequestsBoardPage(),
          ),
          GoRoute(
            path: '/tailor/custom-requests/:id',
            builder: (_, state) => TailorCustomRequestDetailPage(
              requestId: state.pathParameters['id']!,
            ),
          ),
        ],
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            customRequestRepositoryProvider.overrideWithValue(fakeRepo),
          ],
          child: MaterialApp.router(
            theme: AppTheme.light,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Bespoke Two-Piece'), findsOneWidget);
      await tester
          .tap(find.byKey(const Key('tailor_board_filter_needsMaterial')));
      await tester.pumpAndSettle();
      expect(fakeRepo.lastBoardHasMaterialFilter, isFalse);

      await tester.tap(find.byKey(const Key('tailor_board_card_CRQ-2')));
      await tester.pumpAndSettle();

      expect(
        find.textContaining('Customer does NOT have material'),
        findsOneWidget,
      );

      await tester.enterText(
        find.byKey(const Key('tailor_quote_price_field')),
        '65000',
      );
      await tester.enterText(
        find.byKey(const Key('tailor_quote_days_field')),
        '9',
      );
      await tester.enterText(
        find.byKey(const Key('tailor_quote_description_field')),
        'Includes Irish linen, full canvas front, and two fittings.',
      );
      await tester.ensureVisible(
        find.byKey(const Key('tailor_quote_submit_button')),
      );
      await tester.tap(find.byKey(const Key('tailor_quote_submit_button')));
      await tester.pumpAndSettle();

      expect(fakeRepo.lastSubmittedQuote?.priceMinor, 6500000);
      expect(fakeRepo.lastSubmittedQuote?.turnaroundDays, 9);
      expect(
        fakeRepo.lastSubmittedQuote?.description,
        'Includes Irish linen, full canvas front, and two fittings.',
      );
    });

    testWidgets(
        'Checkout with custom quote (hasMaterial=false) hides fabric pickup section',
        (tester) async {
      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            checkoutRepositoryProvider
                .overrideWithValue(_FakeCheckoutRepository()),
            measurementRepositoryProvider
                .overrideWithValue(_FakeMeasurementRepository()),
            lastAddressesStoreProvider.overrideWithValue(_FakeAddressesStore()),
            defaultCountryCodeProvider.overrideWithValue('NG'),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const NewOrderPage(
              customQuote: CustomQuoteCheckoutArgs(
                customQuoteId: 'CQT-1',
                title: 'Royal Velvet Agbada',
                tailorBusinessName: 'Royal Needle',
                priceMinor: 9500000,
                turnaroundDays: 7,
                hasMaterial: false,
              ),
            ),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await scrollPastMapTo(
        tester,
        find.byKey(const Key('tailor_supplies_material_notice')),
      );
      expect(
        find.byKey(const Key('same_pickup_as_delivery_checkbox')),
        findsNothing,
      );
      expect(
        find.byKey(const Key('tailor_supplies_material_notice')),
        findsOneWidget,
      );
    });
  });
}
