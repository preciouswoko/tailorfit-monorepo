import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../browse/presentation/state/catalogue_providers.dart';
import '../../domain/entities/cart_entities.dart';
import '../state/cart_providers.dart';
import 'cart_group_card.dart';

/// The customer's cart, one card per tailor. Used by the cart screen and by
/// "My cart" in the Orders tab.
class CartView extends ConsumerWidget {
  final String browseLabel;
  final VoidCallback? onBrowse;

  const CartView({super.key, required this.browseLabel, this.onBrowse});

  Future<void> _refresh(WidgetRef ref) async {
    final items = ref.read(cartControllerProvider).items;
    for (final item in items) {
      ref.invalidate(designDetailProvider(item.designId));
    }
    await Future.wait([
      for (final item in items)
        ref
            .read(designDetailProvider(item.designId).future)
            .then<void>((_) {}, onError: (_) {}),
    ]);
  }

  Future<void> _remove(
    BuildContext context,
    WidgetRef ref, {
    required List<CartItem> items,
    required String message,
  }) async {
    final messenger = ScaffoldMessenger.of(context);
    final cart = ref.read(cartControllerProvider.notifier);
    for (final item in items) {
      await cart.remove(item.designId);
    }
    messenger
      ..hideCurrentSnackBar()
      ..showSnackBar(
        SnackBar(
          content: Text(message),
          action: SnackBarAction(
            label: 'Undo',
            onPressed: () async {
              for (final item in items) {
                await cart.add(item);
              }
            },
          ),
        ),
      );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    if (ref.watch(cartControllerProvider.select((cart) => cart.isLoading))) {
      return const RingTLoadingView(message: 'Loading your cart...');
    }
    final groups = ref.watch(cartGroupsProvider);
    if (groups.isEmpty) {
      return Center(
        child: SingleChildScrollView(
          child: EmptyStateView(
            icon: Icons.shopping_cart_outlined,
            title: 'Your cart is empty',
            message: 'Add designs you like and order them when you are ready.',
            actionLabel: browseLabel,
            onAction: onBrowse,
          ),
        ),
      );
    }

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => _refresh(ref),
      child: ListView(
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
        children: [
          for (final group in groups) ...[
            CartGroupCard(
              key: Key('cart_group_${group.tailorId}'),
              group: group,
              onRemoveLine: (line) => _remove(
                context,
                ref,
                items: [line.item],
                message: '${line.title} removed from your cart.',
              ),
              onRemoveGroup: () => _remove(
                context,
                ref,
                items: [for (final line in group.lines) line.item],
                message: '${group.tailorBusinessName} removed from your cart.',
              ),
            ),
            const SizedBox(height: 16),
          ],
          Text(
            'Each design is its own order. Delivery is added at checkout, and '
            'you only pay after the tailor accepts.',
            textAlign: TextAlign.center,
            style: AppTextStyles.body(
                fontSize: 12,
                color: AppColors.mutedOn(Theme.of(context).brightness)),
          ),
        ],
      ),
    );
  }
}
