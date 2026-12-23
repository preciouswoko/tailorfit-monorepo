import 'package:flutter_test/flutter_test.dart';
import 'package:tailorfit_mobile/features/wishlist/domain/entities/wishlist_entities.dart';

void main() {
  test('reads the API response', () {
    final wishlist = Wishlist.fromJson(const {
      'shareUrl': 'https://pay.example.com/w/secret',
      'items': [
        {
          'designId': 'DSN-1',
          'title': 'Agbada',
          'tailorBusinessName': 'Aso Oke Atelier',
          'priceMinor': 4500000,
          'status': 'ReadyToPay',
          'amountToPayMinor': 5200000,
          'orderId': 'ORD-1',
        },
      ],
    });

    expect(wishlist.isShared, isTrue);
    expect(wishlist.contains('DSN-1'), isTrue);
    final item = wishlist.items.single;
    expect(item.status, WishlistItemStatus.readyToPay);
    expect(item.amountToPayMinor, 5200000);
    expect(item.orderId, 'ORD-1');
  });

  test('a status this version does not know cannot be ordered or paid for', () {
    expect(
      WishlistItemStatus.fromApi('SomethingNew'),
      WishlistItemStatus.unavailable,
    );
  });
}
