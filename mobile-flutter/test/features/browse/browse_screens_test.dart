import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/domain/repositories/catalogue_repository.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/customer_home_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/market_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/product_detail_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/tailor_profile_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/checkout/domain/entities/checkout_entities.dart';
import 'package:tailorfit_mobile/features/checkout/domain/repositories/checkout_repository.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/pages/new_order_page.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/measure/domain/entities/measurement_entities.dart';
import 'package:tailorfit_mobile/features/measure/domain/repositories/measurement_repository.dart';
import 'package:tailorfit_mobile/features/measure/presentation/state/measure_providers.dart';
import 'package:tailorfit_mobile/features/wishlist/presentation/state/wishlist_providers.dart';

import '../wishlist/wishlist_test_support.dart';

DesignSummary _sampleDesign({
  String id = 'des-1',
  String title = 'Royal Oxblood Agbada',
  int priceMinor = 4500000,
  bool isAvailable = true,
}) =>
    DesignSummary(
      designId: id,
      tailorId: 't-1',
      tailorBusinessName: 'Aso Oke Atelier',
      tailorCity: 'Lagos',
      tailorCountryCode: 'NG',
      title: title,
      category: DesignCategory.agbada,
      priceMinor: priceMinor,
      currency: 'NGN',
      turnaroundDays: 10,
      isAvailable: isAvailable,
      completedOrders: 12,
      averageRating: 4.9,
      ratingCount: 8,
    );

class _FakeCatalogueRepository implements CatalogueRepository {
  bool failOffline = false;
  bool designAvailable = true;
  String? designVideoUrl;
  final List<DesignSearchFilter> capturedFilters = [];
  final List<int> capturedPages = [];

  @override
  Future<PagedResult<DesignSummary>> getBestSellers({
    DesignCategory? category,
    String? city,
    String? countryCode,
    int page = 1,
    int pageSize = 20,
  }) async {
    if (failOffline) throw const NetworkFailure();
    return PagedResult(
      items: [_sampleDesign()],
      page: 1,
      pageSize: pageSize,
      total: 1,
    );
  }

  @override
  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    if (failOffline) throw const NetworkFailure();
    capturedFilters.add(filter);
    capturedPages.add(page);
    if (filter.search == 'nonexistent') {
      return PagedResult(
          items: const [], page: 1, pageSize: pageSize, total: 0);
    }
    if (page == 1) {
      return PagedResult(
        items: List.generate(
          6,
          (i) => _sampleDesign(
            id: 'p1-$i',
            title: 'Page 1 Design $i',
            priceMinor: 3500000 + i * 100000,
          ),
        ),
        page: 1,
        pageSize: 6,
        total: 8,
      );
    }
    return PagedResult(
      items: [
        _sampleDesign(id: 'p2-0', title: 'Page 2 Kaftan', priceMinor: 5200000),
        _sampleDesign(id: 'p2-1', title: 'Page 2 Suit', priceMinor: 8000000),
      ],
      page: 2,
      pageSize: 6,
      total: 8,
    );
  }

  @override
  Future<DesignDetail> getDesignDetail(String designId) async {
    if (failOffline) throw const NetworkFailure();
    return DesignDetail(
      designId: designId,
      tailorId: 't-1',
      tailorBusinessName: 'Aso Oke Atelier',
      tailorCity: 'Lagos',
      tailorCountryCode: 'NG',
      title: 'Royal Oxblood Agbada',
      category: DesignCategory.agbada,
      priceMinor: 4500000,
      currency: 'NGN',
      turnaroundDays: 10,
      isAvailable: designAvailable,
      completedOrders: 12,
      averageRating: 4.9,
      ratingCount: 8,
      description: 'Hand-embroidered ceremonial Agbada crafted in Lagos.',
      photos: const [MediaPhoto(photoId: 'p-1', url: null)],
      videoUrl: designVideoUrl,
    );
  }

  @override
  Future<PagedResult<TailorSummary>> getTailors({
    TailorSearchFilter filter = const TailorSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    if (failOffline) throw const NetworkFailure();
    return const PagedResult(
      items: [
        TailorSummary(
          tailorId: 't-1',
          businessName: 'Aso Oke Atelier',
          city: 'Lagos',
          region: 'Lagos State',
          countryCode: 'NG',
          priceBand: PriceBand.premium,
          leadTimeDays: 7,
        ),
      ],
      page: 1,
      pageSize: 20,
      total: 1,
    );
  }

  @override
  Future<TailorPublicProfile> getTailorProfile(String tailorId) async {
    if (failOffline) throw const NetworkFailure();
    return const TailorPublicProfile(
      tailorId: 't-1',
      businessName: 'Aso Oke Atelier',
      bio: 'Master bespoke tailoring in Lekki.',
      city: 'Lagos',
      region: 'Lagos State',
      countryCode: 'NG',
      priceBand: PriceBand.premium,
      leadTimeDays: 7,
      photos: [MediaPhoto(photoId: 'tp-1', url: null)],
    );
  }

  @override
  Future<PagedResult<DesignSummary>> getTailorDesigns(
    String tailorId, {
    int page = 1,
    int pageSize = 20,
  }) async {
    if (failOffline) throw const NetworkFailure();
    return PagedResult(
      items: [
        _sampleDesign(id: 'td-1', title: 'Ceremonial Gown', isAvailable: true),
        _sampleDesign(
          id: 'td-2',
          title: 'Archive Senator',
          isAvailable: false,
        ),
      ],
      page: 1,
      pageSize: pageSize,
      total: 2,
    );
  }
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  testWidgets(
      'CustomerHomePage renders best sellers in naira and verified tailors',
      (tester) async {
    final repo = _FakeCatalogueRepository();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [catalogueRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: Scaffold(body: CustomerHomePage())),
      ),
    );
    await tester.pumpAndSettle();

    await tester.scrollUntilVisible(
      find.text('₦45,000'),
      100,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.text('Best Sellers'), findsOneWidget);
    await tester.scrollUntilVisible(
      find.text('Royal Oxblood Agbada'),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.text('Royal Oxblood Agbada'), findsOneWidget);
    expect(find.text('₦45,000'), findsOneWidget);

    await tester.scrollUntilVisible(
      find.text('Verified Tailors'),
      200,
      scrollable: find.byType(Scrollable).first,
    );
    expect(find.text('Aso Oke Atelier'), findsWidgets);
  });

  testWidgets('CustomerHomePage shows offline state on NetworkFailure',
      (tester) async {
    final repo = _FakeCatalogueRepository()..failOffline = true;

    await tester.pumpWidget(
      ProviderScope(
        overrides: [catalogueRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: Scaffold(body: CustomerHomePage())),
      ),
    );
    await tester.pumpAndSettle();

    await tester.drag(find.byType(CustomScrollView), const Offset(0, -300));
    await tester.pumpAndSettle();
    expect(find.text('You appear to be offline'), findsWidgets);
    expect(find.text('Try Again'), findsWidgets);
  });

  testWidgets(
      'MarketPage supports search, filters, empty state, and scroll paging',
      (tester) async {
    final repo = _FakeCatalogueRepository();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [catalogueRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: Scaffold(body: MarketPage())),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Page 1 Design 0'), findsOneWidget);
    expect(repo.capturedPages, contains(1));

    // Scroll to trigger page 2 load and bring page 2 items into view
    await tester.drag(find.byType(CustomScrollView), const Offset(0, -1000));
    await tester.pumpAndSettle();
    expect(repo.capturedPages, contains(2));
    await tester.drag(find.byType(CustomScrollView), const Offset(0, -800));
    await tester.pumpAndSettle();
    expect(find.text('Page 2 Kaftan'), findsOneWidget);

    // Search with no matches -> empty state
    await tester.enterText(find.byType(TextField), 'nonexistent');
    await tester.testTextInput.receiveAction(TextInputAction.search);
    await tester.pumpAndSettle();

    expect(find.text('No designs found'), findsOneWidget);
    expect(find.text('Clear Filters'), findsOneWidget);
  });

  testWidgets(
      'ProductDetailPage displays design details and Order now opens NewOrderPage',
      (tester) async {
    final repo = _FakeCatalogueRepository();
    final router = GoRouter(
      initialLocation: '/customer/designs/des-1',
      routes: [
        GoRoute(
          path: '/customer/designs/:designId',
          builder: (_, state) => ProductDetailPage(
            designId: state.pathParameters['designId']!,
          ),
        ),
        GoRoute(
          path: '/customer/orders/new',
          builder: (_, state) => NewOrderPage(
            design: state.extra as DesignDetail?,
          ),
        ),
      ],
    );

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          catalogueRepositoryProvider.overrideWithValue(repo),
          wishlistRepositoryProvider
              .overrideWithValue(FakeWishlistRepository()),
          measurementRepositoryProvider.overrideWithValue(
            _StubMeasurementRepo(),
          ),
          checkoutRepositoryProvider.overrideWithValue(_StubCheckoutRepo()),
          lastAddressesStoreProvider.overrideWithValue(_StubAddressesStore()),
          defaultCountryCodeProvider.overrideWithValue('NG'),
        ],
        child: MaterialApp.router(routerConfig: router),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Royal Oxblood Agbada'), findsOneWidget);
    expect(find.text('₦45,000'), findsOneWidget);
    expect(find.text('Aso Oke Atelier'), findsOneWidget);
    expect(find.text('Order now'), findsOneWidget);
    expect(find.byKey(const Key('design_watch_video_pill')), findsNothing);

    await tester.tap(find.text('Order now'));
    await tester.pumpAndSettle();

    expect(find.byType(NewOrderPage), findsOneWidget);
    expect(find.text('1. Who is this order for?'), findsOneWidget);
  });

  testWidgets(
      'ProductDetailPage shows Watch video CTA when design has a videoUrl',
      (tester) async {
    final repo = _FakeCatalogueRepository()
      ..designVideoUrl = 'https://r2.example/designs/des-1/video.mp4';

    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          catalogueRepositoryProvider.overrideWithValue(repo),
          wishlistRepositoryProvider
              .overrideWithValue(FakeWishlistRepository()),
        ],
        child: const MaterialApp(home: ProductDetailPage(designId: 'des-1')),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.byKey(const Key('design_watch_video_pill')), findsOneWidget);
    expect(find.text('Watch video'), findsOneWidget);
    expect(find.byKey(const Key('design_watch_video_card')), findsOneWidget);
    expect(find.text('Watch showcase video'), findsOneWidget);
  });

  testWidgets('TailorProfilePage renders profile info and designs list',
      (tester) async {
    final repo = _FakeCatalogueRepository();

    await tester.pumpWidget(
      ProviderScope(
        overrides: [catalogueRepositoryProvider.overrideWithValue(repo)],
        child: const MaterialApp(home: TailorProfilePage(tailorId: 't-1')),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Verified Tailor'), findsOneWidget);
    expect(find.text('Aso Oke Atelier'), findsOneWidget);
    expect(find.text('Master bespoke tailoring in Lekki.'), findsOneWidget);
    expect(find.text('Ceremonial Gown'), findsOneWidget);
    expect(find.text('Unavailable'), findsOneWidget);
  });
}

class _StubMeasurementRepo implements MeasurementRepository {
  @override
  Future<List<MeasurementSetSummary>> getSets() async => const [];

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

class _StubCheckoutRepo implements CheckoutRepository {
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
  Future<List<AvailableRider>> getAvailableRiders({String? city}) async =>
      const [];

  @override
  Future<OrderCharges> quoteOrder(
    PlaceOrderRequest request, {
    CheckoutCancelToken? cancelToken,
  }) =>
      throw UnimplementedError();

  @override
  Future<CustomerOrderDetail> placeOrder(PlaceOrderRequest request) =>
      throw UnimplementedError();
}

class _StubAddressesStore implements LastAddressesStore {
  @override
  Future<SavedCheckoutAddresses> load() async => const SavedCheckoutAddresses();

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {}
}
