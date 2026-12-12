import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/premium_entities.dart';

/// Displays remaining monthly body scans on the Measure tab and Quick Scan page.
class ScanQuotaLine extends StatelessWidget {
  final ScanQuota quota;
  final bool darkSurface;

  const ScanQuotaLine({
    super.key,
    required this.quota,
    this.darkSurface = false,
  });

  String get message {
    if (quota.isUnlimited) {
      return 'Unlimited scans with Premium';
    }
    final remaining = quota.remaining ?? 0;
    final total = quota.totalAllowanceThisMonth;
    final resetLabel = formatPremiumDate(quota.resetsAtUtc);
    return '$remaining of $total free scans left this month · resets $resetLabel';
  }

  @override
  Widget build(BuildContext context) {
    final iconColor = quota.isUnlimited
        ? (darkSurface ? AppColors.champagne : AppColors.gold)
        : (quota.isExhausted
            ? (darkSurface ? AppColors.champagne : AppColors.error)
            : (darkSurface ? AppColors.champagne : AppColors.oxblood));
    final textColor =
        darkSurface ? AppColors.champagne : AppColors.ink;

    return Container(
      key: const Key('scan_quota_line'),
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 8),
      decoration: BoxDecoration(
        color: darkSurface
            ? AppColors.oxbloodDeep.withValues(alpha: 0.7)
            : AppColors.card,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(
          color: darkSurface
              ? AppColors.champagne.withValues(alpha: 0.35)
              : AppColors.border,
        ),
      ),
      child: Row(
        children: [
          Icon(
            quota.isUnlimited
                ? Icons.workspace_premium_rounded
                : (quota.isExhausted
                    ? Icons.info_outline_rounded
                    : Icons.camera_alt_outlined),
            size: 16,
            color: iconColor,
          ),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              message,
              style: AppTextStyles.body(
                fontSize: 12.5,
                color: textColor,
                fontWeight: FontWeight.w500,
              ),
            ),
          ),
        ],
      ),
    );
  }
}
