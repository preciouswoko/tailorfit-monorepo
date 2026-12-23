import '../entities/wishlist_entities.dart';

abstract class WishlistRepository {
  Future<Wishlist> getMyWishlist();

  Future<Wishlist> addDesign(String designId);

  Future<void> removeDesign(String designId);

  /// Turns the share link on, or returns the one already on.
  Future<Wishlist> share();

  /// Turns the share link off for good. Sharing again makes a new link.
  Future<void> stopSharing();
}
