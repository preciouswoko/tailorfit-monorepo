import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../measure/domain/entities/measurement_entities.dart';
import '../../domain/entities/tailor_order_entities.dart';

/// The garment lengths the customer picked as a style, for them and the tailor.
class OrderLengthsCard extends StatelessWidget {
  final OrderLengths lengths;
  final MeasurementUnit unit;

  const OrderLengthsCard({
    super.key,
    required this.lengths,
    this.unit = MeasurementUnit.cm,
  });

  Widget _row(String label, HemLevel hem, double? lengthCm, String from) {
    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Text(
        lengthCm == null
            ? '$label: ${hem.label}'
            : '$label: ${hem.label}, about ${unit.formatFromCm(lengthCm)} from $from',
        style: AppTextStyles.label(fontSize: 14, color: AppColors.ink),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final topHem = lengths.topHem;
    final trouserHem = lengths.trouserHem;
    final isEstimate =
        lengths.topLengthCm != null || lengths.trouserLengthCm != null;
    return Card(
      key: const Key('order_lengths_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Garment length', style: AppTextStyles.heading(fontSize: 18)),
            if (topHem != null)
              _row(
                'Top, dress or gown',
                topHem,
                lengths.topLengthCm,
                'the nape of the neck',
              ),
            if (trouserHem != null)
              _row(
                'Trousers or skirt',
                trouserHem,
                lengths.trouserLengthCm,
                'the natural waist',
              ),
            if (isEstimate) ...[
              const SizedBox(height: 6),
              Text(
                'Lengths are estimated from a body scan, in a straight line and without hem allowance.',
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
