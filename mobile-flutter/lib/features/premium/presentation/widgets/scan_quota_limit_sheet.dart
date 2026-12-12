import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/premium_entities.dart';

/// Inline card shown when a free customer has 0 body scans left this month.
class ScanQuotaLimitCard extends StatelessWidget {
  final DateTime? resetsAtUtc;
  final bool premiumAvailable;
  final VoidCallback? onUpgrade;
  final VoidCallback? onEnterManually;

  const ScanQuotaLimitCard({
    super.key,
    this.resetsAtUtc,
    required this.premiumAvailable,
    this.onUpgrade,
    this.onEnterManually,
  });

  @override
  Widget build(BuildContext context) {
    final resetText = resetsAtUtc != null
        ? 'Scan again on ${formatPremiumDate(resetsAtUtc!)}.'
        : null;

    return Card(
      key: const Key('scan_quota_limit_card'),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Row(
              children: [
                const Icon(
                  Icons.workspace_premium_rounded,
                  color: AppColors.gold,
                  size: 22,
                ),
                const SizedBox(width: 8),
                Expanded(
                  child: Text(
                    "You've used this month's free scans.",
                    style: AppTextStyles.heading(fontSize: 17),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 8),
            if (resetText != null)
              Text(
                resetText,
                style: AppTextStyles.body(
                  fontSize: 13.5,
                  color: AppColors.ink,
                ),
              ),
            const SizedBox(height: 4),
            Text(
              'You can still enter measurements by hand.',
              style: AppTextStyles.body(
                fontSize: 13,
                color: AppColors.muted,
              ),
            ),
            const SizedBox(height: 14),
            if (premiumAvailable && onUpgrade != null) ...[
              SizedBox(
                height: 46,
                child: ElevatedButton.icon(
                  key: const Key('quota_limit_upgrade_button'),
                  onPressed: onUpgrade,
                  style: ElevatedButton.styleFrom(
                    backgroundColor: AppColors.gold,
                    foregroundColor: AppColors.card,
                    elevation: 0,
                    shape: RoundedRectangleBorder(
                      borderRadius: BorderRadius.circular(12),
                    ),
                  ),
                  icon: const Icon(Icons.workspace_premium_rounded, size: 18),
                  label: Text(
                    'Upgrade to Premium',
                    style: AppTextStyles.label(
                      fontSize: 14,
                      color: AppColors.card,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
              ),
              const SizedBox(height: 10),
            ],
            if (onEnterManually != null)
              TailorFitOutlinedButton(
                key: const Key('quota_limit_manual_button'),
                label: 'Enter measurements by hand',
                onPressed: onEnterManually,
              ),
          ],
        ),
      ),
    );
  }
}
