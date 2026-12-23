import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../state/cart_providers.dart';

/// App-bar cart icon with the number of designs waiting in the cart.
class CartIconButton extends ConsumerWidget {
  const CartIconButton({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final count =
        ref.watch(cartControllerProvider.select((cart) => cart.items.length));

    return IconButton(
      key: const Key('cart_icon_button'),
      tooltip: count == 1 ? 'Cart, 1 design' : 'Cart, $count designs',
      onPressed: () => context.push('/customer/cart'),
      icon: Badge.count(
        key: const Key('cart_badge'),
        count: count,
        isLabelVisible: count > 0,
        backgroundColor: AppColors.champagne,
        textColor: AppColors.oxblood,
        textStyle: AppTextStyles.label(
          fontSize: 10,
          fontWeight: FontWeight.w700,
        ),
        child: const Icon(
          Icons.shopping_cart_outlined,
          color: AppColors.champagne,
        ),
      ),
    );
  }
}
