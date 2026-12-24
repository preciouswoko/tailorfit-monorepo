import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';

/// Lists values that look unusual, with [advice] on what to do about them.
class UnusualMeasurementsNotice extends StatelessWidget {
  final List<UnusualMeasurement> unusual;
  final MeasurementUnit unit;
  final String advice;

  const UnusualMeasurementsNotice({
    super.key,
    required this.unusual,
    required this.unit,
    required this.advice,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      key: const Key('unusual_measurements_notice'),
      width: double.infinity,
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.25),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.6)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Text(
            unusual.length == 1
                ? 'This measurement looks unusual'
                : 'These measurements look unusual',
            style:
                AppTextStyles.label(fontSize: 13.5, color: AppColors.oxblood),
          ),
          for (final item in unusual) ...[
            const SizedBox(height: 4),
            Text(
              item.describe(unit),
              style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
            ),
          ],
          const SizedBox(height: 6),
          Text(
            advice,
            style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
          ),
        ],
      ),
    );
  }
}
