import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';

/// Lets the customer pick where the top and trousers should end, as a style,
/// so nobody has to measure a length.
class GarmentLengthSection extends StatelessWidget {
  final HemLevel? topHem;
  final HemLevel? trouserHem;
  final ValueChanged<HemLevel?> onTopChanged;
  final ValueChanged<HemLevel?> onTrouserChanged;

  const GarmentLengthSection({
    super.key,
    required this.topHem,
    required this.trouserHem,
    required this.onTopChanged,
    required this.onTrouserChanged,
  });

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'How long should it be?',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 4),
            Text(
              'Pick where it should end on your body. You don\'t need to measure.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            _HemChoices(
              keyPrefix: 'top_hem',
              label: 'Top, dress or gown',
              options: HemLevel.values,
              selected: topHem,
              onChanged: onTopChanged,
            ),
            const SizedBox(height: 12),
            _HemChoices(
              keyPrefix: 'trouser_hem',
              label: 'Trousers or skirt',
              options: HemLevel.forTrousers,
              selected: trouserHem,
              onChanged: onTrouserChanged,
            ),
          ],
        ),
      ),
    );
  }
}

class _HemChoices extends StatelessWidget {
  final String keyPrefix;
  final String label;
  final List<HemLevel> options;
  final HemLevel? selected;
  final ValueChanged<HemLevel?> onChanged;

  const _HemChoices({
    required this.keyPrefix,
    required this.label,
    required this.options,
    required this.selected,
    required this.onChanged,
  });

  Widget _chip(HemLevel? hem) {
    final isSelected = hem == selected;
    return ChoiceChip(
      key: Key('${keyPrefix}_${hem?.apiValue ?? 'AsDesign'}'),
      label: Text(hem?.label ?? 'As in the design'),
      selected: isSelected,
      showCheckmark: false,
      selectedColor: AppColors.oxblood,
      backgroundColor: AppColors.ivory,
      labelStyle: AppTextStyles.label(
        fontSize: 12.5,
        color: isSelected ? AppColors.champagne : AppColors.ink,
      ),
      onSelected: (_) => onChanged(hem),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(label, style: AppTextStyles.label(fontSize: 13.5)),
        const SizedBox(height: 6),
        Wrap(
          spacing: 8,
          runSpacing: 4,
          children: [_chip(null), for (final hem in options) _chip(hem)],
        ),
      ],
    );
  }
}
