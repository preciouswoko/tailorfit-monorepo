import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/catalogue_entities.dart';

/// Placeholder New Order screen reached from Product Details ("Order now").
/// Task T17 replaces this with the full measurement selection & checkout flow.
class NewOrderPlaceholderPage extends StatelessWidget {
  final DesignDetail? design;

  const NewOrderPlaceholderPage({super.key, this.design});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('New Order')),
      body: LayoutBuilder(
        builder: (context, constraints) => SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: ConstrainedBox(
            constraints: BoxConstraints(
              minHeight:
                  (constraints.maxHeight - 48).clamp(0.0, double.infinity),
            ),
            child: Center(
              child: Card(
                child: Padding(
                  padding: const EdgeInsets.all(24),
                  child: Column(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Container(
                        width: 64,
                        height: 64,
                        decoration: BoxDecoration(
                          color: AppColors.champagne.withValues(alpha: 0.25),
                          shape: BoxShape.circle,
                        ),
                        child: const Icon(
                          Icons.shopping_bag_outlined,
                          size: 30,
                          color: AppColors.oxblood,
                        ),
                      ),
                      const SizedBox(height: 16),
                      Text(
                        'Order Checkout Coming Soon',
                        style: AppTextStyles.heading(fontSize: 22),
                        textAlign: TextAlign.center,
                      ),
                      const SizedBox(height: 8),
                      if (design != null) ...[
                        Text(
                          design!.title,
                          style: AppTextStyles.body(
                            fontSize: 16,
                            fontWeight: FontWeight.w600,
                          ),
                          textAlign: TextAlign.center,
                        ),
                        const SizedBox(height: 4),
                        Text(
                          '${design!.tailorBusinessName} • ${CurrencyFormatter.formatNaira(design!.priceMinor)}',
                          style: AppTextStyles.body(
                            fontSize: 14,
                            color: AppColors.gold,
                            fontWeight: FontWeight.w600,
                          ),
                          textAlign: TextAlign.center,
                        ),
                        const SizedBox(height: 12),
                      ],
                      Text(
                        'Measurement selection, delivery options, and payment will be enabled here next.',
                        style: AppTextStyles.body(color: AppColors.muted),
                        textAlign: TextAlign.center,
                      ),
                      const SizedBox(height: 20),
                      TailorFitPrimaryButton(
                        label: 'Back to Design',
                        onPressed: () => context.pop(),
                      ),
                    ],
                  ),
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }
}
