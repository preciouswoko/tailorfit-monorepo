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

/// Modal bottom sheet surfaced when `POST /api/scans` returns HTTP 402.
class ScanQuotaLimitSheet extends StatelessWidget {
  final DateTime? resetsAtUtc;
  final bool premiumAvailable;
  final VoidCallback? onUpgrade;
  final VoidCallback? onEnterManually;

  const ScanQuotaLimitSheet({
    super.key,
    this.resetsAtUtc,
    required this.premiumAvailable,
    this.onUpgrade,
    this.onEnterManually,
  });

  static Future<void> show(
    BuildContext context, {
    DateTime? resetsAtUtc,
    required bool premiumAvailable,
    VoidCallback? onUpgrade,
    VoidCallback? onEnterManually,
  }) {
    return showModalBottomSheet<void>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (sheetContext) {
        return SafeArea(
          child: Padding(
            padding: const EdgeInsets.fromLTRB(20, 16, 20, 24),
            child: ScanQuotaLimitSheet(
              resetsAtUtc: resetsAtUtc,
              premiumAvailable: premiumAvailable,
              onUpgrade: onUpgrade == null
                  ? null
                  : () {
                      Navigator.of(sheetContext).pop();
                      onUpgrade();
                    },
              onEnterManually: onEnterManually == null
                  ? null
                  : () {
                      Navigator.of(sheetContext).pop();
                      onEnterManually();
                    },
            ),
          ),
        );
      },
    );
  }

  @override
  Widget build(BuildContext context) {
    final resetText = resetsAtUtc != null
        ? 'Scan again on ${formatPremiumDate(resetsAtUtc!)}.'
        : null;

    return Column(
      key: const Key('scan_quota_limit_sheet'),
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Center(
          child: Container(
            width: 40,
            height: 4,
            decoration: BoxDecoration(
              color: AppColors.border,
              borderRadius: BorderRadius.circular(2),
            ),
          ),
        ),
        const SizedBox(height: 16),
        Row(
          children: [
            const Icon(
              Icons.workspace_premium_rounded,
              color: AppColors.gold,
              size: 26,
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Text(
                "You've used this month's free scans.",
                style: AppTextStyles.heading(fontSize: 20),
              ),
            ),
          ],
        ),
        const SizedBox(height: 10),
        if (resetText != null) ...[
          Text(
            resetText,
            style: AppTextStyles.body(fontSize: 14, color: AppColors.ink),
          ),
          const SizedBox(height: 6),
        ],
        Text(
          'You can still enter measurements by hand.',
          style: AppTextStyles.body(fontSize: 13.5, color: AppColors.muted),
        ),
        const SizedBox(height: 20),
        if (premiumAvailable && onUpgrade != null) ...[
          SizedBox(
            height: 50,
            child: ElevatedButton.icon(
              key: const Key('quota_sheet_upgrade_button'),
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
                  fontSize: 15,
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
            key: const Key('quota_sheet_manual_button'),
            label: 'Enter measurements by hand',
            onPressed: onEnterManually,
          ),
      ],
    );
  }
}
