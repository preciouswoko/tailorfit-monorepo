import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../widgets/cart_view.dart';

/// The cart on its own screen, opened from the cart icon.
class CartPage extends StatelessWidget {
  const CartPage({super.key});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('My cart')),
      body: CartView(
        browseLabel: 'Keep browsing',
        onBrowse: () => context.pop(),
      ),
    );
  }
}
