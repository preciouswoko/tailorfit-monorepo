import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../browse/domain/entities/catalogue_entities.dart';
import '../../domain/entities/cart_entities.dart';
import '../state/cart_providers.dart';

/// Adds a design to the cart, then turns into a shortcut to the cart.
class AddToCartButton extends ConsumerWidget {
  final DesignSummary design;
  final String? designIdeaId;

  const AddToCartButton({super.key, required this.design, this.designIdeaId});

  Future<void> _add(BuildContext context, WidgetRef ref) async {
    final messenger = ScaffoldMessenger.of(context);
    final added = await ref
        .read(cartControllerProvider.notifier)
        .add(CartItem.fromDesign(design, designIdeaId: designIdeaId));
    // On success the button turns into "View cart" and the cart badge goes up.
    // A message would cover that button.
    if (added) return;
    messenger
      ..hideCurrentSnackBar()
      ..showSnackBar(
        const SnackBar(
          content: Text('Your cart is full. Order or remove a design first.'),
        ),
      );
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final inCart = ref.watch(
      cartControllerProvider.select((cart) => cart.itemFor(design.designId)),
    );
    // A new choice from design ideas replaces the plain design in the cart.
    final isSameChoice = inCart != null &&
        (designIdeaId == null || inCart.designIdeaId == designIdeaId);

    return TailorFitOutlinedButton(
      key: const Key('add_to_cart_button'),
      label: isSameChoice ? 'View cart' : 'Add to cart',
      onPressed: isSameChoice
          ? () => context.push('/customer/cart')
          : () => _add(context, ref),
    );
  }
}
