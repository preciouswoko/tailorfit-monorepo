import '../../domain/entities/wishlist_entities.dart';
import '../../domain/repositories/wishlist_repository.dart';
import '../datasources/wishlist_remote_datasource.dart';

class WishlistRepositoryImpl implements WishlistRepository {
  final WishlistRemoteDatasource _remote;

  const WishlistRepositoryImpl(this._remote);

  @override
  Future<Wishlist> getMyWishlist() => _remote.getMyWishlist();

  @override
  Future<Wishlist> addDesign(String designId) => _remote.addDesign(designId);

  @override
  Future<void> removeDesign(String designId) => _remote.removeDesign(designId);

  @override
  Future<void> returnGift(String designId) => _remote.returnGift(designId);

  @override
  Future<Wishlist> share() => _remote.share();

  @override
  Future<void> stopSharing() => _remote.stopSharing();
}
