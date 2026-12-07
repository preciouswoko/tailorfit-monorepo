import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';

/// Branded `cm` / `in` toggle used on current measurements, history, and manual entry.
class MeasurementUnitToggle extends StatelessWidget {
  final MeasurementUnit unit;
  final ValueChanged<MeasurementUnit> onChanged;

  const MeasurementUnitToggle({
    super.key,
    required this.unit,
    required this.onChanged,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      decoration: BoxDecoration(
        color: AppColors.ivory,
        borderRadius: BorderRadius.circular(10),
        border: Border.all(color: AppColors.border),
      ),
      padding: const EdgeInsets.all(2),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          _Segment(
            label: 'cm',
            selected: unit == MeasurementUnit.cm,
            onTap: () => onChanged(MeasurementUnit.cm),
          ),
          _Segment(
            label: 'in',
            selected: unit == MeasurementUnit.inches,
            onTap: () => onChanged(MeasurementUnit.inches),
          ),
        ],
      ),
    );
  }
}

class _Segment extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _Segment({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return InkWell(
      borderRadius: BorderRadius.circular(8),
      onTap: onTap,
      child: Container(
        padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 6),
        decoration: BoxDecoration(
          color: selected ? AppColors.oxblood : Colors.transparent,
          borderRadius: BorderRadius.circular(8),
        ),
        child: Text(
          label,
          style: AppTextStyles.label(
            fontSize: 12,
            color: selected ? AppColors.champagne : AppColors.ink,
          ),
        ),
      ),
    );
  }
}
