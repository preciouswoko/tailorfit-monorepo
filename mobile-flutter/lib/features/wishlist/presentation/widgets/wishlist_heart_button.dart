import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../state/wishlist_providers.dart';

/// Saves a design to the wishlist, or takes it off.
class WishlistHeartButton extends ConsumerStatefulWidget {
  final String designId;

  const WishlistHeartButton({super.key, required this.designId});

  @override
  ConsumerState<WishlistHeartButton> createState() =>
      _WishlistHeartButtonState();
}

class _WishlistHeartButtonState extends ConsumerState<WishlistHeartButton> {
  bool _busy = false;

  Future<void> _toggle({required bool isSaved}) async {
    final messenger = ScaffoldMessenger.of(context);
    final router = GoRouter.of(context);
    final notifier = ref.read(wishlistProvider.notifier);
    setState(() => _busy = true);
    try {
      if (isSaved) {
        await notifier.remove(widget.designId);
      } else {
        await notifier.add(widget.designId);
      }
      messenger
        ..hideCurrentSnackBar()
        ..showSnackBar(
          isSaved
              ? const SnackBar(content: Text('Removed from your wishlist.'))
              : SnackBar(
                  content: const Text('Saved to your wishlist.'),
                  action: SnackBarAction(
                    label: 'View',
                    onPressed: () => router.push('/customer/wishlist'),
                  ),
                ),
        );
    } catch (error) {
      messenger.showSnackBar(
        SnackBar(
          content: Text(
            error is AppFailure
                ? error.message
                : 'Your wishlist could not be updated. Please try again.',
          ),
        ),
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final wishlist = ref.watch(wishlistProvider);
    final isSaved = wishlist.valueOrNull?.contains(widget.designId) ?? false;

    return IconButton(
      key: const Key('wishlist_heart_button'),
      tooltip: isSaved ? 'Remove from wishlist' : 'Save to wishlist',
      onPressed: _busy || wishlist.isLoading
          ? null
          : () => _toggle(isSaved: isSaved),
      icon: Icon(
        isSaved ? Icons.favorite_rounded : Icons.favorite_border_rounded,
      ),
    );
  }
}
