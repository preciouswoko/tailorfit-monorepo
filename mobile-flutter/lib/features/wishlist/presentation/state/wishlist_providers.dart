import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:url_launcher/url_launcher.dart';

import '../../../../core/network/api_client.dart';
import '../../data/datasources/wishlist_remote_datasource.dart';
import '../../data/repositories/wishlist_repository_impl.dart';
import '../../domain/entities/wishlist_entities.dart';
import '../../domain/repositories/wishlist_repository.dart';

final wishlistRepositoryProvider = Provider<WishlistRepository>((ref) {
  return WishlistRepositoryImpl(
    WishlistRemoteDatasource(ref.watch(apiClientProvider)),
  );
});

/// Opens WhatsApp with [message] ready to send. False when nothing could open
/// it. Overridable in widget tests.
typedef WhatsAppSharer = Future<bool> Function(String message);

final whatsAppSharerProvider = Provider<WhatsAppSharer>((ref) {
  return (message) async {
    try {
      return await launchUrl(
        Uri.https('wa.me', '/', {'text': message}),
        mode: LaunchMode.externalApplication,
      );
    } catch (_) {
      return false;
    }
  };
});

/// The signed-in customer's wishlist, shared by the heart button and the
/// Wishlist screen. Dropped when neither is showing, so another account on the
/// same phone never sees it.
class WishlistNotifier extends AutoDisposeAsyncNotifier<Wishlist> {
  WishlistRepository get _repository => ref.read(wishlistRepositoryProvider);

  @override
  Future<Wishlist> build() {
    return ref.watch(wishlistRepositoryProvider).getMyWishlist();
  }

  /// Reloads without blanking the screen; a failed reload keeps the old list.
  Future<void> refresh() async {
    final latest = await _repository.getMyWishlist();
    state = AsyncData(latest);
  }

  Future<void> add(String designId) async {
    state = AsyncData(await _repository.addDesign(designId));
  }

  Future<void> remove(String designId) async {
    await _repository.removeDesign(designId);
    final current = state.valueOrNull;
    if (current == null) return;
    state = AsyncData(
      Wishlist(
        items: current.items.where((i) => i.designId != designId).toList(),
        shareUrl: current.shareUrl,
      ),
    );
  }

  Future<void> returnGift(String designId) async {
    await _repository.returnGift(designId);
    await refresh();
  }

  Future<void> share() async {
    state = AsyncData(await _repository.share());
  }

  Future<void> stopSharing() async {
    await _repository.stopSharing();
    state = AsyncData(Wishlist(items: state.valueOrNull?.items ?? const []));
  }
}

final wishlistProvider =
    AsyncNotifierProvider.autoDispose<WishlistNotifier, Wishlist>(
  WishlistNotifier.new,
);
