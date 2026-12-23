import 'package:flutter/material.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/voucher_entities.dart';

/// One voucher: what it takes off, its code and when it works.
class VoucherCard extends StatelessWidget {
  final VoucherTerms terms;

  /// Short facts under the terms, such as who gave it or how often it was used.
  final List<String> details;
  final Widget? badge;
  final Widget? action;

  const VoucherCard({
    super.key,
    required this.terms,
    this.details = const [],
    this.badge,
    this.action,
  });

  static String formatDate(DateTime date) {
    const months = [
      'Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', //
      'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec',
    ];
    return '${date.day} ${months[date.month - 1]} ${date.year}';
  }

  @override
  Widget build(BuildContext context) {
    final expires = terms.expiresAtUtc;
    final facts = [
      if (terms.minOrderMinor > 0)
        'On designs from ${CurrencyFormatter.formatNaira(terms.minOrderMinor)}',
      if (expires != null) 'Until ${formatDate(expires.toLocal())}',
      ...details,
    ];
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Expanded(
                  child: Text(
                    terms.valueLabel,
                    style: AppTextStyles.heading(fontSize: 18),
                  ),
                ),
                if (badge != null) ...[const SizedBox(width: 8), badge!],
              ],
            ),
            const SizedBox(height: 4),
            Text(terms.description, style: AppTextStyles.body(fontSize: 13.5)),
            const SizedBox(height: 10),
            Row(
              children: [
                Expanded(
                  child: Align(
                    alignment: AlignmentDirectional.centerStart,
                    child: VoucherCodeChip(code: terms.code),
                  ),
                ),
                if (action != null) action!,
              ],
            ),
            if (facts.isNotEmpty) ...[
              const SizedBox(height: 10),
              Text(
                facts.join(' · '),
                style: AppTextStyles.body(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class VoucherCodeChip extends StatelessWidget {
  final String code;

  const VoucherCodeChip({super.key, required this.code});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.3),
        borderRadius: BorderRadius.circular(8),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.5)),
      ),
      child: Text(
        code,
        style: AppTextStyles.label(fontSize: 13, fontWeight: FontWeight.w700)
            .copyWith(letterSpacing: 0.8),
      ),
    );
  }
}
