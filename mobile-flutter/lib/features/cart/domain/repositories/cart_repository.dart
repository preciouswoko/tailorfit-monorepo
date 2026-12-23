import '../entities/cart_entities.dart';

abstract interface class CartRepository {
  Future<List<CartItem>> load();
  Future<void> save(List<CartItem> items);
}
