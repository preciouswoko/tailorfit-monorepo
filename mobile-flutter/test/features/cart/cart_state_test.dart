import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/browse/presentation/state/catalogue_providers.dart';
import 'package:tailorfit_mobile/features/cart/data/datasources/cart_local_datasource.dart';
import 'package:tailorfit_mobile/features/cart/data/repositories/cart_repository_impl.dart';
import 'package:tailorfit_mobile/features/cart/domain/entities/cart_entities.dart';
import 'package:tailorfit_mobile/features/cart/presentation/state/cart_providers.dart';

import 'cart_test_support.dart';

void main() {
  group('CartRepositoryImpl', () {
    test('keeps every field and never mixes accounts', () async {
      final local = CartLocalDatasource(MemoryPreferences());
      final ada = CartRepositoryImpl(local, userId: 'ada');
      final bola = CartRepositoryImpl(local, userId: 'bola');

      await ada.save([
        CartItem.fromDesign(sampleDesign('d-1'), designIdeaId: 'idea-9'),
      ]);

      final loaded = (await ada.load()).single;
      expect(loaded.designId, 'd-1');
      expect(loaded.tailorId, 't-1');
      expect(loaded.tailorBusinessName, 'Aso Oke Atelier');
      expect(loaded.title, 'Design d-1');
      expect(loaded.priceMinor, 4500000);
      expect(loaded.designIdeaId, 'idea-9');
      expect(await bola.load(), isEmpty);
    });

    test('damaged storage gives an empty cart', () async {
      final preferences = MemoryPreferences();
      preferences.values['tailorfit.cart.v1.ada'] = '{"broken":';
      final repository =
          CartRepositoryImpl(CartLocalDatasource(preferences), userId: 'ada');

      expect(await repository.load(), isEmpty);
    });

    test('nothing is stored while signed out', () async {
      final preferences = MemoryPreferences();
      final repository =
          CartRepositoryImpl(CartLocalDatasource(preferences), userId: null);

      await repository.save([CartItem.fromDesign(sampleDesign('d-1'))]);

      expect(preferences.values, isEmpty);
    });
  });

  group('CartController', () {
    test('an add made before the saved cart loads keeps both', () async {
      final repository =
          MemoryCartRepository([CartItem.fromDesign(sampleDesign('d-1'))]);
      final cart = CartController(repository);

      await cart.add(CartItem.fromDesign(sampleDesign('d-2')));

      expect(repository.saved.map((i) => i.designId), ['d-1', 'd-2']);
    });

    test('adding a design again updates it instead of repeating it', () async {
      final repository = MemoryCartRepository();
      final cart = CartController(repository);

      await cart.add(CartItem.fromDesign(sampleDesign('d-1')));
      await cart.add(
        CartItem.fromDesign(sampleDesign('d-1'), designIdeaId: 'idea-1'),
      );

      expect(repository.saved.single.designIdeaId, 'idea-1');
    });

    test('refuses a new design once full', () async {
      final repository = MemoryCartRepository([
        for (var i = 0; i < CartController.maxItems; i++)
          CartItem.fromDesign(sampleDesign('d-$i')),
      ]);
      final cart = CartController(repository);

      expect(
        await cart.add(CartItem.fromDesign(sampleDesign('extra'))),
        isFalse,
      );
      expect(repository.saved, hasLength(CartController.maxItems));
    });
  });

  test(
      'groups by tailor with live prices, and leaves unavailable designs out '
      'of the total', () async {
    final container = ProviderContainer(
      overrides: [
        cartRepositoryProvider.overrideWithValue(
          MemoryCartRepository([
            CartItem.fromDesign(sampleDesign('gone')),
            CartItem.fromDesign(sampleDesign('dearer')),
            CartItem.fromDesign(sampleDesign('other', tailorId: 't-2')),
            CartItem.fromDesign(sampleDesign('paused')),
          ]),
        ),
        catalogueRepositoryProvider.overrideWithValue(
          FakeCatalogue([
            sampleDesign('dearer', priceMinor: 5000000),
            sampleDesign('other', tailorId: 't-2'),
            sampleDesign('paused', isAvailable: false),
          ]),
        ),
      ],
    );
    addTearDown(container.dispose);
    container.listen(cartGroupsProvider, (_, __) {});
    await pumpEventQueue();

    final groups = container.read(cartGroupsProvider);

    expect(groups.map((g) => g.tailorId), ['t-1', 't-2']);
    expect(groups.first.lines, hasLength(3));
    expect(groups.first.totalMinor, 5000000);
    expect(groups.first.nextLine!.item.designId, 'dearer');
    expect(groups.first.nextLine!.hasPriceChanged, isTrue);
  });
}
