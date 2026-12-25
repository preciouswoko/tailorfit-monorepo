import 'package:tailorfit_mobile/core/errors/app_failure.dart';
import 'package:tailorfit_mobile/features/wishlist/domain/entities/wishlist_entities.dart';
import 'package:tailorfit_mobile/features/wishlist/domain/repositories/wishlist_repository.dart';

WishlistItem wishlistItem(
  String designId, {
  WishlistItemStatus status = WishlistItemStatus.needsDetails,
  int? amountToPayMinor,
  int? giftAmountMinor,
  String? giftedByName,
  int? giftedAmountMinor,
  String? orderId,
}) =>
    WishlistItem(
      designId: designId,
      title: 'Design $designId',
      tailorBusinessName: 'Aso Oke Atelier',
      priceMinor: 4500000,
      status: status,
      amountToPayMinor: amountToPayMinor,
      giftAmountMinor: giftAmountMinor,
      giftedByName: giftedByName,
      giftedAmountMinor: giftedAmountMinor,
      orderId: orderId,
    );

class FakeWishlistRepository implements WishlistRepository {
  FakeWishlistRepository([this.items = const []]);

  List<WishlistItem> items;
  String? shareUrl;
  int linksMade = 0;
  bool failNext = false;

  Wishlist get _list => Wishlist(items: List.of(items), shareUrl: shareUrl);

  void _failIfAsked() {
    if (!failNext) return;
    failNext = false;
    throw const NetworkFailure();
  }

  @override
  Future<Wishlist> getMyWishlist() async {
    _failIfAsked();
    return _list;
  }

  @override
  Future<Wishlist> addDesign(String designId) async {
    _failIfAsked();
    items = [wishlistItem(designId), ...items];
    return _list;
  }

  @override
  Future<void> removeDesign(String designId) async {
    _failIfAsked();
    items = items.where((i) => i.designId != designId).toList();
  }

  @override
  Future<void> returnGift(String designId) async {
    _failIfAsked();
    items = items
        .map(
          (i) => i.designId == designId
              ? wishlistItem(designId, status: WishlistItemStatus.needsDetails)
              : i,
        )
        .toList();
  }

  @override
  Future<Wishlist> share() async {
    _failIfAsked();
    shareUrl ??= 'https://pay.example.com/w/secret-${++linksMade}';
    return _list;
  }

  @override
  Future<void> stopSharing() async {
    _failIfAsked();
    shareUrl = null;
  }
}
