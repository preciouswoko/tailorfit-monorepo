import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// The customer's code, to read out in person when goods change hands.
class HandoverCodeCard extends StatelessWidget {
  final String title;
  final String advice;

  const HandoverCodeCard({
    super.key,
    required this.title,
    required this.advice,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(14),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            title,
            style: AppTextStyles.heading(
              fontSize: 20,
              color: AppColors.champagne,
            ),
          ),
          const SizedBox(height: 6),
          Text(
            advice,
            style: AppTextStyles.body(
              fontSize: 13,
              color: AppColors.ivory,
            ),
          ),
        ],
      ),
    );
  }
}

/// Shown instead of the code when the customer turned codes off.
class HandoverCodeOffBanner extends StatelessWidget {
  const HandoverCodeOffBanner({super.key});

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.22),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.45)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            'No code needed. You turned delivery codes off.',
            style: AppTextStyles.body(
              fontSize: 13.5,
              color: AppColors.ink,
              fontWeight: FontWeight.w500,
            ),
          ),
          const SizedBox(height: 6),
          TextButton(
            key: const Key('pin_off_settings_link'),
            style: TextButton.styleFrom(
              padding: EdgeInsets.zero,
              minimumSize: const Size(0, 32),
              tapTargetSize: MaterialTapTargetSize.shrinkWrap,
            ),
            onPressed: () => context.push('/customer/delivery-code'),
            child: const Text('Delivery code settings'),
          ),
        ],
      ),
    );
  }
}
