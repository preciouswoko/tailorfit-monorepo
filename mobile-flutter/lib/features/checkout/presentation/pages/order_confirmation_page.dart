import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../cart/presentation/widgets/continue_cart_checkout.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/entities/checkout_entities.dart';

/// Confirmation screen shown right after `POST /api/orders` succeeds (201).
class OrderConfirmationPage extends StatelessWidget {
  final CustomerOrderDetail order;
  final String tailorBusinessName;

  /// Set for catalogue designs, to offer what's left in the cart from the same
  /// tailor.
  final String? tailorId;

  const OrderConfirmationPage({
    super.key,
    required this.order,
    required this.tailorBusinessName,
    this.tailorId,
  });

  @override
  Widget build(BuildContext context) {
    final tailorLabel = tailorBusinessName.trim().isNotEmpty
        ? tailorBusinessName.trim()
        : 'your tailor';
    final isAlreadyAccepted = order.status == OrderStatus.accepted;

    return Scaffold(
      appBar: AppBar(
        title: Text(isAlreadyAccepted ? 'Order confirmed' : 'Order sent'),
        automaticallyImplyLeading: false,
      ),
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Center(
            child: Card(
              margin: EdgeInsets.zero,
              child: Padding(
                padding: const EdgeInsets.all(24),
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Container(
                      width: 64,
                      height: 64,
                      decoration: BoxDecoration(
                        color: AppColors.success.withValues(alpha: 0.12),
                        shape: BoxShape.circle,
                      ),
                      child: const Icon(
                        Icons.check_circle_outline_rounded,
                        size: 36,
                        color: AppColors.success,
                      ),
                    ),
                    const SizedBox(height: 16),
                    Text(
                      isAlreadyAccepted
                          ? 'Order confirmed with $tailorLabel'
                          : 'Order sent to $tailorLabel',
                      style: AppTextStyles.heading(fontSize: 22),
                      textAlign: TextAlign.center,
                    ),
                    const SizedBox(height: 10),
                    Text(
                      isAlreadyAccepted
                          ? '$tailorLabel already quoted and accepted this order. Pay now so they can get started.'
                          : "Order sent to $tailorLabel. We'll tell you when they accept, then you can pay. You haven't been charged.",
                      style: AppTextStyles.body(
                        fontSize: 14,
                        color: AppColors.muted,
                      ),
                      textAlign: TextAlign.center,
                    ),
                    const SizedBox(height: 24),
                    if (tailorId != null)
                      ContinueCartCheckout(tailorId: tailorId!),
                    TailorFitPrimaryButton(
                      key: const Key('confirmation_view_order_button'),
                      label: isAlreadyAccepted
                          ? 'Pay & view order'
                          : 'View order',
                      onPressed: () {
                        context.go('/customer?tab=orders');
                        context.push('/customer/orders/${order.orderId}');
                      },
                    ),
                    const SizedBox(height: 10),
                    TailorFitOutlinedButton(
                      key: const Key('confirmation_back_home_button'),
                      label: 'Back to home',
                      onPressed: () => context.go('/customer'),
                    ),
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
