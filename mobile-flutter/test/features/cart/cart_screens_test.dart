import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/shared/entities/gender.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/product_detail_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/cart/domain/entities/cart_entities.dart';
import 'package:tailorfit_mobile/features/cart/presentation/pages/cart_page.dart';
import 'package:tailorfit_mobile/features/cart/presentation/state/cart_providers.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/pages/new_order_page.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/customer_orders/domain/repositories/customer_orders_repository.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/pages/customer_orders_page.dart';
import 'package:tailorfit_mobile/features/customer_orders/presentation/state/customer_order_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/tailor_orders/domain/entities/tailor_order_entities.dart';

import 'cart_test_support.dart';
import '../../support/scroll_past_map.dart';

class _Measurements implements MeasurementRepository {
  @override
  Future<List<MeasurementSetSummary>> getSets() async => [
        MeasurementSetSummary(
          setId: 'set-1',
          name: 'Me',
          gender: Gender.female,
          versionCount: 1,
          updatedAtUtc: DateTime.utc(2026, 12, 10),
          current: MeasurementVersion(
            versionId: 'ver-1',
            setId: 'set-1',
            number: 1,
            source: MeasurementSource.manual,
            isEstimate: false,
            values: const MeasurementValues(chestCm: 100),
            createdAtUtc: DateTime.utc(2026, 12, 10),
          ),
        ),
      ];

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _Addresses implements LastAddressesStore {
  static const _address = OrderAddress(
    line: '18 Berkley Street',
    city: 'Lagos',
    countryCode: 'NG',
    phoneNumber: '+2348012345678',
    latitude: 6.4,
    longitude: 3.3,
  );

  @override
  Future<SavedCheckoutAddresses> load() async =>
      const SavedCheckoutAddresses(deliveryAddress: _address);

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {}
}

class _Checkout implements CheckoutRepository {
  final List<PlaceOrderRequest> placed = [];

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) async {
    placed.add(request);
    return CustomerOrderDetail(
      orderId: 'ord-${placed.length}',
      designId: request.designId,
      tailorId: 't-1',
      title: 'Order ${placed.length}',
      status: OrderStatus.placed,
      group: OrderGroup.inProgress,
      priceMinor: 4500000,
      currency: 'NGN',
      requiresMaterialPickup: true,
      deliveryMethod: DeliveryMethod.delivery,
      placedAtUtc: DateTime.utc(2026, 12, 23),
      nextActions: const [],
      events: const [],
    );
  }

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);

  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) =>
      throw const UnknownFailure();

  @override
  Future<FreeTripsBalance> getFreeTrips() => throw Exception('not needed');

  @override
  Future<List<AvailableRider>> getAvailableRiders({String? city}) async => [];
}

class _Orders implements CustomerOrdersRepository {
  @override
  Future<OrderPage> listMyOrders({
    OrderGroup? group,
    int page = 1,
    int pageSize = 20,
  }) async =>
      const OrderPage(items: [], page: 1, pageSize: 20, total: 0);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

void main() {
  late MemoryCartRepository cart;
  late _Checkout checkout;

  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);
  setUp(() {
    cart = MemoryCartRepository();
    checkout = _Checkout();
  });

  Future<void> pumpApp(
    WidgetTester tester,
    FakeCatalogue catalogue, {
    String start = '/customer/cart',
  }) async {
    tester.view.physicalSize = const Size(700, 2600);
    tester.view.devicePixelRatio = 1;
    addTearDown(tester.view.reset);
    final router = GoRouter(
      initialLocation: start,
      routes: [
        GoRoute(
          path: '/customer',
          builder: (_, __) => const Scaffold(body: CustomerOrdersPage()),
        ),
        GoRoute(path: '/customer/cart', builder: (_, __) => const CartPage()),
        GoRoute(
          path: '/customer/designs/:id',
          builder: (_, state) => ProductDetailPage(
            designId: state.pathParameters['id']!,
            designIdeaId: state.uri.queryParameters['designIdeaId'],
          ),
        ),
        GoRoute(
          path: '/customer/orders/new',
          builder: (_, state) => switch (state.extra) {
            final DesignIdeaOrderArgs args => NewOrderPage(
                design: args.design,
                designIdeaId: args.designIdeaId,
              ),
            final extra => NewOrderPage(design: extra as DesignDetail?),
          },
        ),
      ],
    );
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          cartRepositoryProvider.overrideWithValue(cart),
          catalogueRepositoryProvider.overrideWithValue(catalogue),
          checkoutRepositoryProvider.overrideWithValue(checkout),
          measurementRepositoryProvider.overrideWithValue(_Measurements()),
          lastAddressesStoreProvider.overrideWithValue(_Addresses()),
          customerOrdersRepositoryProvider.overrideWithValue(_Orders()),
          quoteDebounceDurationProvider.overrideWithValue(Duration.zero),
          defaultCountryCodeProvider.overrideWithValue('NG'),
        ],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();
  }

  testWidgets('a design is added from its page and shows in the cart',
      (tester) async {
    await pumpApp(
      tester,
      FakeCatalogue([sampleDesign('d-1')]),
      start: '/customer/designs/d-1',
    );

    await tester.tap(find.text('Add to cart'));
    await tester.pumpAndSettle();
    expect(cart.saved.single.designId, 'd-1');
    expect(
      find.descendant(
        of: find.byKey(const Key('cart_badge')),
        matching: find.text('1'),
      ),
      findsOneWidget,
    );

    await tester.tap(find.text('View cart'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('cart_group_t-1')), findsOneWidget);
    expect(find.byKey(const Key('cart_line_d-1')), findsOneWidget);
  });

  testWidgets('each tailor has its own total, and removing can be undone',
      (tester) async {
    final designs = [
      sampleDesign('d-1'),
      sampleDesign('d-2', priceMinor: 1500000),
      sampleDesign('d-3', tailorId: 't-2', tailorName: 'Kemi Couture'),
    ];
    cart.saved = designs.map(CartItem.fromDesign).toList();
    await pumpApp(tester, FakeCatalogue(designs));

    Finder total(String tailorId, String amount) => find.descendant(
          of: find.byKey(Key('cart_group_$tailorId')),
          matching: find.byWidgetPredicate(
            (w) =>
                w is Text &&
                w.key == Key('cart_total_$tailorId') &&
                w.data == amount,
          ),
        );
    expect(total('t-1', '₦60,000'), findsOneWidget);
    expect(total('t-2', '₦45,000'), findsOneWidget);

    await tester.tap(find.byKey(const Key('cart_remove_group_t-1')));
    await tester.pumpAndSettle();
    expect(cart.saved.map((i) => i.designId), ['d-3']);

    await tester.tap(find.text('Undo'));
    await tester.pumpAndSettle();
    expect(cart.saved, hasLength(3));
  });

  testWidgets(
      'checkout orders the designs of one tailor one after the other and '
      'keeps the design idea', (tester) async {
    final designs = [
      sampleDesign('d-1', title: 'Agbada'),
      sampleDesign('d-2', title: 'Kaftan'),
      sampleDesign('d-3', tailorId: 't-2'),
    ];
    cart.saved = [
      CartItem.fromDesign(designs[0]),
      CartItem.fromDesign(designs[1], designIdeaId: 'idea-7'),
      CartItem.fromDesign(designs[2]),
    ];
    await pumpApp(tester, FakeCatalogue(designs));

    Future<void> placeOrder() async {
      final page = find.descendant(
        of: find.byType(NewOrderPage),
        matching: find.byType(Scrollable),
      );
      final terms = find.byKey(const Key('cancellation-terms-accept'));
      await scrollPastMapTo(tester, terms, scrollable: page.first);
      await tester.tap(terms);
      await tester.pumpAndSettle();
      final place = find.byKey(const Key('place_order_button'));
      await scrollPastMapTo(tester, place, scrollable: page.first);
      await tester.tap(place);
      await tester.pumpAndSettle();
    }

    await tester.tap(find.byKey(const Key('cart_checkout_t-1')));
    await tester.pumpAndSettle();
    await placeOrder();
    expect(cart.saved.map((i) => i.designId), ['d-2', 'd-3']);

    await tester.tap(find.text('Next in your cart: Kaftan'));
    await tester.pumpAndSettle();
    await placeOrder();

    expect(checkout.placed.map((r) => r.designId), ['d-1', 'd-2']);
    expect(checkout.placed.last.designIdeaId, 'idea-7');
    expect(cart.saved.map((i) => i.designId), ['d-3']);
    expect(
      find.byKey(const Key('confirmation_next_in_cart_button')),
      findsNothing,
    );
  });

  testWidgets('a design that became unavailable is not sent to checkout',
      (tester) async {
    cart.saved = [CartItem.fromDesign(sampleDesign('d-1'))];
    final catalogue = FakeCatalogue([sampleDesign('d-1')]);
    await pumpApp(tester, catalogue);

    catalogue.designs['d-1'] = sampleDesign('d-1', isAvailable: false);
    await tester.tap(find.byKey(const Key('cart_checkout_t-1')));
    await tester.pumpAndSettle();

    expect(find.byType(NewOrderPage), findsNothing);
    expect(find.text('Unavailable right now'), findsOneWidget);
    expect(find.text('Currently unavailable'), findsOneWidget);
  });

  testWidgets('offline, the cart still shows the saved designs and prices',
      (tester) async {
    cart.saved = [CartItem.fromDesign(sampleDesign('d-1'))];
    await pumpApp(tester, FakeCatalogue([])..offline = true);

    expect(find.text('Design d-1'), findsOneWidget);
    expect(find.text('₦45,000'), findsWidgets);

    await tester.tap(find.byKey(const Key('cart_checkout_t-1')));
    await tester.pumpAndSettle();
    expect(find.textContaining('internet connection'), findsOneWidget);
  });

  testWidgets('the Orders tab has My cart next to the order lists',
      (tester) async {
    cart.saved = [CartItem.fromDesign(sampleDesign('d-1'))];
    await pumpApp(
      tester,
      FakeCatalogue([sampleDesign('d-1')]),
      start: '/customer',
    );
    expect(find.text('No active orders'), findsOneWidget);

    await tester.tap(find.text('My cart (1)'));
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('cart_line_d-1')), findsOneWidget);

    await tester.tap(find.text('Active'));
    await tester.pumpAndSettle();
    expect(find.text('No active orders'), findsOneWidget);
  });
}
