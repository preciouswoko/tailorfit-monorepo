import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:google_fonts/google_fonts.dart';
import 'package:tailorfit_mobile/features/browse/data/datasources/recent_searches_local_datasource.dart';
import 'package:tailorfit_mobile/features/browse/data/repositories/recent_searches_repository_impl.dart';
import 'package:tailorfit_mobile/features/browse/domain/entities/recent_searches.dart';
import 'package:tailorfit_mobile/features/browse/presentation/pages/market_page.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/recent_searches_provider.dart';

import '../cart/cart_test_support.dart';

void main() {
  setUpAll(() => GoogleFonts.config.allowRuntimeFetching = false);

  group('RecentSearches', () {
    test('newest first, and a repeat moves up instead of doubling', () {
      var searches = <String>[];
      for (final term in ['Agbada', 'Kaftan', '  agbada ', '   ']) {
        searches = RecentSearches.add(searches, term);
      }
      expect(searches, ['agbada', 'Kaftan']);
    });

    test('keeps only the latest entries', () {
      var searches = <String>[];
      for (var i = 0; i < 12; i++) {
        searches = RecentSearches.add(searches, 'term $i');
      }
      expect(searches, hasLength(RecentSearches.maxEntries));
      expect(searches.first, 'term 11');
    });
  });

  test('searches are stored separately for each account', () async {
    final local = RecentSearchesLocalDatasource(MemoryPreferences());
    final ada = RecentSearchesRepositoryImpl(local, userId: 'ada');
    await ada.save(['Agbada']);

    expect(await ada.load(), ['Agbada']);
    expect(
      await RecentSearchesRepositoryImpl(local, userId: 'bola').load(),
      isEmpty,
    );
  });

  testWidgets('market search is remembered, reused, removed and cancelled',
      (tester) async {
    final catalogue = FakeCatalogue([sampleDesign('d-1')]);
    final preferences = MemoryPreferences();
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          catalogueRepositoryProvider.overrideWithValue(catalogue),
          recentSearchesRepositoryProvider.overrideWithValue(
            RecentSearchesRepositoryImpl(
              RecentSearchesLocalDatasource(preferences),
              userId: 'ada',
            ),
          ),
        ],
        child: const MaterialApp(home: Scaffold(body: MarketPage())),
      ),
    );
    await tester.pumpAndSettle();
    final panel = find.byKey(const Key('recent_searches_panel'));

    await tester.tap(find.byType(TextField));
    await tester.pumpAndSettle();
    expect(panel, findsNothing, reason: 'nothing searched yet');

    for (final term in ['Agbada', 'Kaftan']) {
      await tester.enterText(find.byType(TextField), term);
      await tester.testTextInput.receiveAction(TextInputAction.search);
      await tester.pumpAndSettle();
    }
    await tester.tap(find.byTooltip('Clear search'));
    await tester.tap(find.byType(TextField));
    await tester.pumpAndSettle();
    expect(panel, findsOneWidget);

    await tester.tap(find.byKey(const Key('recent_search_Agbada')));
    await tester.pumpAndSettle();
    expect(catalogue.searches.last.search, 'Agbada');
    expect(panel, findsNothing);
    expect(find.text('Design d-1'), findsOneWidget);

    await tester.tap(find.byTooltip('Clear search'));
    await tester.tap(find.byType(TextField));
    await tester.pumpAndSettle();
    await tester.tap(
      find.descendant(
        of: find.byKey(const Key('recent_search_Kaftan')),
        matching: find.byIcon(Icons.close),
      ),
    );
    await tester.pumpAndSettle();
    expect(find.byKey(const Key('recent_search_Kaftan')), findsNothing);
    expect(find.byKey(const Key('recent_search_Agbada')), findsOneWidget);

    await tester.tap(find.byKey(const Key('market_search_cancel')));
    await tester.pumpAndSettle();
    expect(panel, findsNothing);
    expect(find.text('Design d-1'), findsOneWidget);
  });
}
