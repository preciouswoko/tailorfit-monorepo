import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:go_router/go_router.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/catalogue_entities.dart';
import 'package:tailorfit_mobile/features/browse/domain/repositories/catalogue_repository.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/market_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/checkout/domain/services/last_addresses_store.dart';
import 'package:tailorfit_mobile/features/checkout/presentation/state/checkout_providers.dart';
import 'package:tailorfit_mobile/features/tailor_matching/domain/entities/tailor_matching_entities.dart';
import 'package:tailorfit_mobile/features/tailor_matching/domain/repositories/tailor_matching_repository.dart';
import 'package:tailorfit_mobile/features/tailor_matching/presentation/pages/find_tailor_page.dart';
import 'package:tailorfit_mobile/features/tailor_matching/presentation/state/tailor_matching_providers.dart';
import 'package:tailorfit_mobile/shared/themes/app_theme.dart';

class _RecordedQuery {
  final double latitude;
  final double longitude;
  final TailorMatchFilter filter;
  final int page;

  _RecordedQuery({
    required this.latitude,
    required this.longitude,
    required this.filter,
    required this.page,
  });
}

class _FakeMatchingRepo implements TailorMatchingRepository {
  TailorMatchResults Function(_RecordedQuery q) responder;
  final List<_RecordedQuery> queries = [];

  _FakeMatchingRepo(this.responder);

  @override
  Future<TailorMatchResults> findMatches({
    required double latitude,
    required double longitude,
    TailorMatchFilter filter = const TailorMatchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async {
    final recorded = _RecordedQuery(
      latitude: latitude,
      longitude: longitude,
      filter: filter,
      page: page,
    );
    queries.add(recorded);
    return responder(recorded);
  }
}

class _FakeLocationResolver implements CustomerMatchLocationResolver {
  final CustomerMatchLocation? location;

  const _FakeLocationResolver(this.location);

  @override
  Future<CustomerMatchLocation?> resolveLocation() async => location;
}

class _MemoryAddressesStore implements LastAddressesStore {
  SavedCheckoutAddresses saved = const SavedCheckoutAddresses();

  @override
  Future<SavedCheckoutAddresses> load() async => saved;

  @override
  Future<void> save(SavedCheckoutAddresses addresses) async {
    saved = addresses;
  }
}

class _StubCatalogueRepo implements CatalogueRepository {
  @override
  Future<PagedResult<DesignSummary>> searchDesigns({
    DesignSearchFilter filter = const DesignSearchFilter(),
    int page = 1,
    int pageSize = 20,
  }) async =>
      const PagedResult(items: [], page: 1, pageSize: 20, total: 0);

  @override
  dynamic noSuchMethod(Invocation invocation) => super.noSuchMethod(invocation);
}

TailorMatch _match({
  required String id,
  required String name,
  String city = 'Lagos',
  double distanceKm = 2.4,
  double? rating = 4.8,
  int ratingCount = 12,
  PriceBand band = PriceBand.standard,
  int leadTimeDays = 7,
  double score = 88.5,
}) {
  return TailorMatch(
    tailorId: id,
    businessName: name,
    city: city,
    countryCode: 'NG',
    priceBand: band,
    leadTimeDays: leadTimeDays,
    distanceKm: distanceKm,
    averageRating: rating,
    ratingCount: ratingCount,
    completedOrders: 10,
    score: score,
    matchedCategory: false,
  );
}

void main() {
  setUpAll(() {
    GoogleFonts.config.allowRuntimeFetching = false;
  });

  group('FindTailorPage', () {
    testWidgets(
        'renders ranked results with Best match on first card, no raw score, and navigates to tailor profile',
        (tester) async {
      final repo = _FakeMatchingRepo(
        (_) => TailorMatchResults(
          items: [
            _match(
              id: 'TLR-1',
              name: 'Adire Atelier',
              distanceKm: 2.4,
              rating: 4.9,
              ratingCount: 18,
              band: PriceBand.premium,
              leadTimeDays: 10,
              score: 94.2,
            ),
            _match(
              id: 'TLR-2',
              name: 'Kano Stitch House',
              distanceKm: 5.1,
              rating: 4.5,
              ratingCount: 6,
              band: PriceBand.standard,
              leadTimeDays: 7,
              score: 81.0,
            ),
          ],
          page: 1,
          pageSize: 20,
          total: 2,
          searchedRadiusKm: 10,
          widened: false,
        ),
      );

      String? navigatedTailorId;
      final router = GoRouter(
        routes: [
          GoRoute(path: '/', builder: (_, __) => const FindTailorPage()),
          GoRoute(
            path: '/customer/tailors/:tailorId',
            builder: (_, state) {
              navigatedTailorId = state.pathParameters['tailorId'];
              return Scaffold(body: Text('Tailor $navigatedTailorId'));
            },
          ),
        ],
      );
      addTearDown(router.dispose);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorMatchingRepositoryProvider.overrideWithValue(repo),
            customerMatchLocationResolverProvider.overrideWithValue(
              const _FakeLocationResolver(
                CustomerMatchLocation(
                  latitude: 6.4474,
                  longitude: 3.4723,
                  label: 'Saved address (Lagos)',
                  fromSavedAddress: true,
                ),
              ),
            ),
          ],
          child: MaterialApp.router(
            theme: AppTheme.light,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.text('Adire Atelier'), findsOneWidget);
      expect(find.text('Kano Stitch House'), findsOneWidget);
      expect(find.text('Lagos · 2.4 km away'), findsOneWidget);
      expect(find.text('4.9 (18)'), findsOneWidget);
      expect(find.text('Usually ready in 10 days'), findsOneWidget);
      // Small Best match badge appears on the first card only.
      expect(find.byKey(const Key('best_match_badge')), findsOneWidget);
      expect(find.text('Best match'), findsOneWidget);
      // Raw score is never shown.
      expect(find.textContaining('94.2'), findsNothing);
      expect(find.textContaining('81.0'), findsNothing);
      // Widened banner hidden when widened is false.
      expect(
        find.byKey(const Key('find_tailor_widened_banner')),
        findsNothing,
      );

      await tester.tap(find.byKey(const Key('tailor_match_card_TLR-1')));
      await tester.pumpAndSettle();
      expect(navigatedTailorId, 'TLR-1');
    });

    testWidgets('shows widened radius banner when widened is true',
        (tester) async {
      final repo = _FakeMatchingRepo(
        (_) => TailorMatchResults(
          items: [_match(id: 'TLR-9', name: 'Victoria Island Cuts', distanceKm: 28.5)],
          page: 1,
          pageSize: 20,
          total: 1,
          searchedRadiusKm: 40,
          widened: true,
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorMatchingRepositoryProvider.overrideWithValue(repo),
            customerMatchLocationResolverProvider.overrideWithValue(
              const _FakeLocationResolver(
                CustomerMatchLocation(
                  latitude: 6.45,
                  longitude: 3.39,
                  label: 'Current location',
                  fromSavedAddress: false,
                ),
              ),
            ),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const FindTailorPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.byKey(const Key('find_tailor_widened_banner')),
        findsOneWidget,
      );
      expect(
        find.text('Not many tailors nearby, so we looked up to 40 km away.'),
        findsOneWidget,
      );
    });

    testWidgets('shows empty state and clears filters on tap', (tester) async {
      final repo = _FakeMatchingRepo((q) {
        if (q.filter.category == DesignCategory.agbada) {
          return const TailorMatchResults(
            items: [],
            page: 1,
            pageSize: 20,
            total: 0,
            searchedRadiusKm: 80,
            widened: true,
          );
        }
        return TailorMatchResults(
          items: [_match(id: 'TLR-3', name: 'Any Tailor Studio')],
          page: 1,
          pageSize: 20,
          total: 1,
          searchedRadiusKm: 10,
          widened: false,
        );
      });

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorMatchingRepositoryProvider.overrideWithValue(repo),
            customerMatchLocationResolverProvider.overrideWithValue(
              const _FakeLocationResolver(
                CustomerMatchLocation(
                  latitude: 6.45,
                  longitude: 3.39,
                  label: 'Current location',
                  fromSavedAddress: false,
                ),
              ),
            ),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const FindTailorPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('match_category_Agbada')));
      await tester.pumpAndSettle();

      expect(
        find.text(
          'No tailors can make this yet. Try a later date or another category.',
        ),
        findsOneWidget,
      );

      await tester.tap(find.text('Clear filters'));
      await tester.pumpAndSettle();

      expect(find.text('Any Tailor Studio'), findsOneWidget);
      expect(repo.queries.last.filter.category, isNull);
    });

    testWidgets('shows location-missing state when neither pin nor GPS exists',
        (tester) async {
      final repo = _FakeMatchingRepo(
        (_) => TailorMatchResults(
          items: [_match(id: 'TLR-7', name: 'Lekki Bespoke')],
          page: 1,
          pageSize: 20,
          total: 1,
          searchedRadiusKm: 10,
          widened: false,
        ),
      );
      final store = _MemoryAddressesStore();

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorMatchingRepositoryProvider.overrideWithValue(repo),
            customerMatchLocationResolverProvider
                .overrideWithValue(const _FakeLocationResolver(null)),
            lastAddressesStoreProvider.overrideWithValue(store),
            defaultCountryCodeProvider.overrideWithValue('NG'),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const FindTailorPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(
        find.byKey(const Key('find_tailor_location_missing_card')),
        findsOneWidget,
      );
      expect(
        find.byKey(const Key('find_tailor_add_address_button')),
        findsOneWidget,
      );
      expect(repo.queries, isEmpty);

      // Adding a delivery address pin saves it and triggers matching.
      await tester.tap(find.byKey(const Key('find_tailor_add_address_button')));
      await tester.pumpAndSettle();
      await tester.enterText(
        find.byKey(const Key('quick_address_city_field')),
        'Lagos',
      );
      await tester.enterText(
        find.byKey(const Key('quick_address_lat_field')),
        '6.4474',
      );
      await tester.enterText(
        find.byKey(const Key('quick_address_lng_field')),
        '3.4723',
      );
      await tester.tap(find.byKey(const Key('quick_address_save_button')));
      await tester.pumpAndSettle();

      expect(find.text('Lekki Bespoke'), findsOneWidget);
      expect(repo.queries.single.latitude, 6.4474);
      expect(repo.queries.single.longitude, 3.4723);
    });

    testWidgets('sends selected category and priceBand filters as query parameters',
        (tester) async {
      final repo = _FakeMatchingRepo(
        (_) => TailorMatchResults(
          items: [_match(id: 'TLR-4', name: 'Gown Makers')],
          page: 1,
          pageSize: 20,
          total: 1,
          searchedRadiusKm: 10,
          widened: false,
        ),
      );

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            tailorMatchingRepositoryProvider.overrideWithValue(repo),
            customerMatchLocationResolverProvider.overrideWithValue(
              const _FakeLocationResolver(
                CustomerMatchLocation(
                  latitude: 6.45,
                  longitude: 3.39,
                  label: 'Saved address (Lagos)',
                  fromSavedAddress: true,
                ),
              ),
            ),
          ],
          child: MaterialApp(
            theme: AppTheme.light,
            home: const FindTailorPage(),
          ),
        ),
      );
      await tester.pumpAndSettle();

      await tester.tap(find.byKey(const Key('match_category_Agbada')));
      await tester.pumpAndSettle();
      await tester.tap(find.byKey(const Key('match_price_Premium')));
      await tester.pumpAndSettle();

      expect(repo.queries.last.filter.category, DesignCategory.agbada);
      expect(repo.queries.last.filter.priceBand, PriceBand.premium);
      expect(repo.queries.last.latitude, 6.45);
      expect(repo.queries.last.longitude, 3.39);
    });
  });

  group('MarketPage custom fabric entry point', () {
    testWidgets('shows Have your own fabric card and navigates to /customer/find-tailor',
        (tester) async {
      var openedFindTailor = false;
      final router = GoRouter(
        routes: [
          GoRoute(
            path: '/',
            builder: (_, __) => const Scaffold(body: MarketPage()),
          ),
          GoRoute(
            path: '/customer/find-tailor',
            builder: (_, __) {
              openedFindTailor = true;
              return const Scaffold(body: Text('Find Tailor Screen'));
            },
          ),
        ],
      );
      addTearDown(router.dispose);

      await tester.pumpWidget(
        ProviderScope(
          overrides: [
            catalogueRepositoryProvider.overrideWithValue(_StubCatalogueRepo()),
          ],
          child: MaterialApp.router(
            theme: AppTheme.light,
            routerConfig: router,
          ),
        ),
      );
      await tester.pumpAndSettle();

      expect(find.byKey(const Key('market_find_tailor_card')), findsOneWidget);
      expect(find.text('Find a\nTailor'), findsOneWidget);
      expect(find.text('Drop a\nDesign'), findsOneWidget);
      expect(find.text('Fabric\nIdeas'), findsOneWidget);

      await tester.tap(find.byKey(const Key('market_find_tailor_button')));
      await tester.pumpAndSettle();

      expect(openedFindTailor, isTrue);
    });
  });
}
