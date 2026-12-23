import '../../domain/entities/cart_entities.dart';
import '../../domain/repositories/cart_repository.dart';
import '../datasources/cart_local_datasource.dart';

class CartRepositoryImpl implements CartRepository {
  final CartLocalDatasource _local;
  final String? _userId;

  const CartRepositoryImpl(this._local, {required String? userId})
      : _userId = userId;

  @override
  Future<List<CartItem>> load() async {
    final userId = _userId;
    if (userId == null) return const [];
    try {
      return await _local.read(userId);
    } catch (_) {
      // Unreadable storage starts an empty cart instead of breaking the app.
      return const [];
    }
  }

  @override
  Future<void> save(List<CartItem> items) async {
    final userId = _userId;
    if (userId == null) return;
    try {
      await _local.write(userId, items);
    } catch (_) {
      // The cart still works until the app closes; never block ordering.
    }
  }
}
