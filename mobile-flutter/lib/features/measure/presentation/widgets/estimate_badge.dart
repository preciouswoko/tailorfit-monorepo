import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// Compact badge clearly labelling Quick Scan numbers as estimates.
/// Per AGENTS.md & NDPA rules, scan results are never described as a 3D scan.
class EstimateBadge extends StatelessWidget {
  final String label;

  const EstimateBadge({
    super.key,
    this.label = 'Estimate',
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: AppColors.gold.withValues(alpha: 0.16),
        borderRadius: BorderRadius.circular(20),
        border: Border.all(color: AppColors.gold),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          const Icon(
            Icons.info_outline,
            size: 14,
            color: AppColors.oxblood,
          ),
          const SizedBox(width: 4),
          Text(
            label,
            style: AppTextStyles.label(
              color: AppColors.oxblood,
              fontSize: 11,
            ),
          ),
        ],
      ),
    );
  }
}

class EstimateDisclaimerBanner extends StatelessWidget {
  const EstimateDisclaimerBanner({super.key});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(14),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.24),
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.6)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          const Icon(
            Icons.straighten_rounded,
            size: 20,
            color: AppColors.oxblood,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Text(
              'These numbers are photo-based estimates, not a precision tape measurement. Review or refine them in Manual Entry before placing a bespoke order.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
            ),
          ),
        ],
      ),
    );
  }
}
