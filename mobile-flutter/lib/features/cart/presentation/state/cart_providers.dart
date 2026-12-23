import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/storage/preferences_storage.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../../browse/presentation/state/catalogue_providers.dart';
import '../../data/datasources/cart_local_datasource.dart';
import '../../data/repositories/cart_repository_impl.dart';
import '../../domain/entities/cart_entities.dart';
import '../../domain/repositories/cart_repository.dart';

final cartRepositoryProvider = Provider<CartRepository>((ref) {
  final userId = ref.watch(
    authControllerProvider.select((state) => state.session?.userId),
  );
  return CartRepositoryImpl(
    CartLocalDatasource(ref.watch(preferencesStorageProvider)),
    userId: userId,
  );
});

class CartState {
  final List<CartItem> items;
  final bool isLoading;

  const CartState({this.items = const [], this.isLoading = true});

  CartItem? itemFor(String designId) =>
      items.where((item) => item.designId == designId).firstOrNull;
}

class CartController extends StateNotifier<CartState> {
  static const int maxItems = 30;

  final CartRepository _repository;
  late final Future<void> _loaded;

  CartController(this._repository) : super(const CartState()) {
    _loaded = _load();
  }

  Future<void> _load() async {
    final saved = await _repository.load();
    if (mounted) state = CartState(items: saved, isLoading: false);
  }

  /// Adds [item], replacing an earlier entry for the same design. Returns false
  /// when the cart is full.
  Future<bool> add(CartItem item) async {
    await _loaded;
    if (!mounted) return false;
    final index =
        state.items.indexWhere((entry) => entry.designId == item.designId);
    if (index < 0 && state.items.length >= maxItems) return false;
    await _save(
      index < 0 ? [...state.items, item] : ([...state.items]..[index] = item),
    );
    return true;
  }

  Future<void> remove(String designId) async {
    await _loaded;
    if (!mounted || state.itemFor(designId) == null) return;
    await _save(
      state.items.where((item) => item.designId != designId).toList(),
    );
  }

  Future<void> _save(List<CartItem> items) {
    state = CartState(items: items, isLoading: false);
    return _repository.save(items);
  }
}

/// Rebuilt when the signed-in account changes, so each person on a shared
/// phone only sees their own cart.
final cartControllerProvider = StateNotifierProvider<CartController, CartState>(
  (ref) => CartController(ref.watch(cartRepositoryProvider)),
);

/// The cart grouped by tailor, with each design's current price, photo and
/// availability from the catalogue.
final cartGroupsProvider = Provider.autoDispose<List<CartGroup>>((ref) {
  final items = ref.watch(cartControllerProvider.select((cart) => cart.items));
  return CartGroup.fromLines([
    for (final item in items) _currentLine(ref, item),
  ]);
});

CartLine _currentLine(Ref ref, CartItem item) {
  final design = ref.watch(designDetailProvider(item.designId));
  return CartLine(
    item: item,
    current: design.valueOrNull,
    isRemoved: design.error is NotFoundFailure,
  );
}
