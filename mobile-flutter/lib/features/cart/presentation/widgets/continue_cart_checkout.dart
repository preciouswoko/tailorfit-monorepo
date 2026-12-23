import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../state/cart_providers.dart';
import 'cart_checkout_button.dart';

/// Shown after an order is placed: moves on to the next design in the cart
/// from the same tailor. Takes no space when there is none.
class ContinueCartCheckout extends ConsumerWidget {
  final String tailorId;

  const ContinueCartCheckout({super.key, required this.tailorId});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final next = ref
        .watch(cartGroupsProvider)
        .where((group) => group.tailorId == tailorId)
        .firstOrNull
        ?.nextLine;
    if (next == null) return const SizedBox.shrink();

    return Padding(
      padding: const EdgeInsets.only(bottom: 10),
      child: CartCheckoutButton(
        key: const Key('confirmation_next_in_cart_button'),
        line: next,
        label: 'Next in your cart: ${next.title}',
        resetTo: '/customer?tab=orders',
      ),
    );
  }
}
