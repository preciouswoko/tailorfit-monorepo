import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../browse/presentation/state/catalogue_providers.dart';
import '../../domain/entities/wishlist_entities.dart';
import '../state/wishlist_providers.dart';
import '../widgets/wishlist_item_card.dart';
import '../widgets/wishlist_share_card.dart';

/// Designs the customer saved, and the link that lets anyone pay for them.
class WishlistPage extends ConsumerStatefulWidget {
  const WishlistPage({super.key});

  @override
  ConsumerState<WishlistPage> createState() => _WishlistPageState();
}

class _WishlistPageState extends ConsumerState<WishlistPage> {
  bool _busy = false;

  void _showMessage(String message) {
    if (!mounted) return;
    ScaffoldMessenger.of(context)
      ..hideCurrentSnackBar()
      ..showSnackBar(SnackBar(content: Text(message)));
  }

  /// Runs one change at a time and shows its failure, if any.
  Future<void> _run(Future<void> Function() action) async {
    if (_busy) return;
    setState(() => _busy = true);
    try {
      await action();
    } catch (error) {
      _showMessage(
        error is AppFailure
            ? error.message
            : 'Something went wrong. Please try again.',
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  /// The share link, turned on first if the list is still private.
  Future<String?> _shareUrl() async {
    final current = ref.read(wishlistProvider).valueOrNull?.shareUrl;
    if (current != null) return current;
    await ref.read(wishlistProvider.notifier).share();
    if (!mounted) return null;
    return ref.read(wishlistProvider).valueOrNull?.shareUrl;
  }

  Future<void> _shareOnWhatsApp() => _run(() async {
        final url = await _shareUrl();
        if (url == null) return;
        final opened = await ref.read(whatsAppSharerProvider)(
          'Here is my TailorFit wishlist. You can pay for anything on it: $url',
        );
        if (!opened) {
          await Clipboard.setData(ClipboardData(text: url));
          _showMessage('WhatsApp could not open, so the link was copied.');
        }
      });

  Future<void> _copyLink() => _run(() async {
        final url = await _shareUrl();
        if (url == null) return;
        await Clipboard.setData(ClipboardData(text: url));
        _showMessage('Link copied.');
      });

  Future<void> _stopSharing() async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Stop sharing?'),
        content: const Text(
          'The link you sent will stop working. Sharing again makes a new one.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Keep sharing'),
          ),
          TextButton(
            key: const Key('wishlist_stop_sharing_confirm'),
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: const Text('Stop sharing'),
          ),
        ],
      ),
    );
    if (confirmed != true) return;
    await _run(ref.read(wishlistProvider.notifier).stopSharing);
  }

  /// Opens [path], then reloads because the item's status may have moved on.
  Future<void> _open(String path, {Object? extra}) async {
    await context.push(path, extra: extra);
    if (!mounted) return;
    await _refresh();
  }

  Future<void> _refresh() async {
    try {
      await ref.read(wishlistProvider.notifier).refresh();
    } catch (_) {
      _showMessage('Your wishlist could not be refreshed.');
    }
  }

  Future<void> _addDetails(WishlistItem item) => _run(() async {
        final design = await ref
            .read(catalogueRepositoryProvider)
            .getDesignDetail(item.designId);
        if (!mounted) return;
        await _open('/customer/orders/new', extra: design);
      });

  Future<void> _returnGift(WishlistItem item) async {
    final giver = item.giftedByName ?? 'the sender';
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: const Text('Return this gift?'),
        content: Text(
          'We will refund $giver automatically. This cannot be undone.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Keep gift'),
          ),
          TextButton(
            key: const Key('wishlist_return_gift_confirm'),
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: const Text('Return gift'),
          ),
        ],
      ),
    );
    if (confirmed != true) return;
    await _run(() async {
      await ref.read(wishlistProvider.notifier).returnGift(item.designId);
      _showMessage('Gift returned. Refund is on the way to $giver.');
    });
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Wishlist')),
      body: ref.watch(wishlistProvider).when(
            loading: () =>
                const RingTLoadingView(message: 'Loading your wishlist...'),
            error: (error, _) => ErrorStateView(
              error: error,
              onRetry: () => ref.invalidate(wishlistProvider),
            ),
            data: _buildList,
          ),
    );
  }

  Widget _buildList(Wishlist wishlist) {
    if (wishlist.items.isEmpty) {
      return EmptyStateView(
        icon: Icons.favorite_border_rounded,
        title: 'Nothing saved yet',
        message: 'Tap the heart on a design you love. You can then share your '
            'wishlist so someone else can pay for it.',
        actionLabel: 'Browse designs',
        onAction: () => context.go('/customer?tab=market'),
      );
    }

    return RefreshIndicator(
      onRefresh: _refresh,
      child: ListView(
        padding: const EdgeInsets.all(16),
        children: [
          WishlistShareCard(
            isShared: wishlist.isShared,
            isBusy: _busy,
            onShareWhatsApp: _shareOnWhatsApp,
            onCopyLink: _copyLink,
            onStopSharing: _stopSharing,
          ),
          const SizedBox(height: 12),
          for (final item in wishlist.items) ...[
            WishlistItemCard(
              item: item,
              onOpen: () => _open('/customer/designs/${item.designId}'),
              onRemove: () => _run(
                () => ref.read(wishlistProvider.notifier).remove(item.designId),
              ),
              onAddDetails: () => _addDetails(item),
              onOpenOrder: () => _open('/customer/orders/${item.orderId}'),
              onReturnGift: item.status == WishlistItemStatus.gifted
                  ? () => _returnGift(item)
                  : null,
            ),
            const SizedBox(height: 8),
          ],
        ],
      ),
    );
  }
}
