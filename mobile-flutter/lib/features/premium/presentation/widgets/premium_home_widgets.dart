import 'package:flutter/material.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/premium_entities.dart';

/// Compact champagne-on-oxblood badge placed next to the customer Home greeting
/// whenever `isPremium` is true.
class PremiumGreetingBadge extends StatelessWidget {
  final VoidCallback? onTap;

  const PremiumGreetingBadge({super.key, this.onTap});

  @override
  Widget build(BuildContext context) {
    final badge = Container(
      key: const Key('home_premium_badge'),
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: AppColors.oxbloodDeep,
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: AppColors.champagne.withValues(alpha: 0.7)),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          const Icon(
            Icons.workspace_premium_rounded,
            size: 14,
            color: AppColors.champagne,
          ),
          const SizedBox(width: 4),
          Text(
            'Premium',
            style: AppTextStyles.label(
              fontSize: 11,
              color: AppColors.champagne,
              fontWeight: FontWeight.w600,
            ),
          ),
        ],
      ),
    );

    if (onTap == null) return badge;
    return InkWell(
      onTap: onTap,
      borderRadius: BorderRadius.circular(20),
      child: badge,
    );
  }
}

/// Oxblood Home card promoting TailorFit Premium to free customers when
/// `subscription.available` is true. Hidden when already Premium or unavailable.
class PremiumUpgradeCard extends StatelessWidget {
  final PremiumSubscription subscription;
  final VoidCallback onUpgrade;

  const PremiumUpgradeCard({
    super.key,
    required this.subscription,
    required this.onUpgrade,
  });

  @override
  Widget build(BuildContext context) {
    if (subscription.isPremium || !subscription.available) {
      return const SizedBox.shrink();
    }

    final priceLabel =
        '${CurrencyFormatter.formatNaira(subscription.priceMinor)}/month';

    return Container(
      key: const Key('home_premium_card'),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(16),
      ),
      child: Row(
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    const Icon(
                      Icons.workspace_premium_rounded,
                      size: 16,
                      color: AppColors.champagne,
                    ),
                    const SizedBox(width: 6),
                    Text(
                      'TailorFit Premium',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.champagne,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 6),
                Text(
                  'Unlimited body scans',
                  style: AppTextStyles.heading(
                    fontSize: 18,
                    color: AppColors.ivory,
                  ),
                ),
                const SizedBox(height: 2),
                Text(
                  priceLabel,
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.champagne,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ],
            ),
          ),
          const SizedBox(width: 12),
          ElevatedButton(
            key: const Key('home_premium_upgrade_button'),
            onPressed: onUpgrade,
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.gold,
              foregroundColor: AppColors.card,
              elevation: 0,
              padding: const EdgeInsets.symmetric(horizontal: 18, vertical: 12),
              shape: RoundedRectangleBorder(
                borderRadius: BorderRadius.circular(12),
              ),
            ),
            child: Text(
              'Upgrade',
              style: AppTextStyles.label(
                fontSize: 13,
                color: AppColors.card,
                fontWeight: FontWeight.w600,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
