import 'package:flutter/material.dart';

import '../../../../shared/entities/gender.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';

/// The saved measurements under their section headings. Empty ones are left
/// out. On a scan estimate, numbers a photo can't show say what to check.
class MeasurementGroupList extends StatelessWidget {
  final MeasurementValues values;
  final MeasurementUnit unit;
  final bool isEstimate;

  /// Leaves the bust measurements off an estimate for a man or boy.
  final Gender? gender;

  const MeasurementGroupList({
    super.key,
    required this.values,
    required this.unit,
    required this.isEstimate,
    this.gender,
  });

  bool _shows(MeasurementFieldSpec spec) =>
      values.valueFor(spec.key) != null &&
      (!isEstimate || spec.suits(gender));

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        for (final group in MeasurementGroup.values)
          if (MeasurementFieldSpec.all.any((s) => s.group == group && _shows(s)))
            ...[
              Padding(
                padding: const EdgeInsets.only(top: 8, bottom: 6),
                child: Text(
                  group.label,
                  style: AppTextStyles.label(
                    color: AppColors.gold,
                    fontSize: 12.5,
                  ),
                ),
              ),
              for (final spec in MeasurementFieldSpec.all)
                if (spec.group == group && _shows(spec))
                  _MeasurementRow(
                    spec: spec,
                    value: unit.formatFromCm(values.valueFor(spec.key)!),
                    isEstimate: isEstimate,
                  ),
            ],
      ],
    );
  }
}

class _MeasurementRow extends StatelessWidget {
  final MeasurementFieldSpec spec;
  final String value;
  final bool isEstimate;

  const _MeasurementRow({
    required this.spec,
    required this.value,
    required this.isEstimate,
  });

  @override
  Widget build(BuildContext context) {
    final check = !isEstimate
        ? null
        : switch (spec.scanBasis) {
            ScanBasis.photo => null,
            ScanBasis.workedOut => 'Worked out, check with a tape',
            ScanBasis.suggestedSize => 'Suggested size, change to taste',
          };
    return Padding(
      padding: const EdgeInsets.symmetric(vertical: 5),
      child: Row(
        mainAxisAlignment: MainAxisAlignment.spaceBetween,
        children: [
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(spec.label, style: AppTextStyles.body(fontSize: 14)),
                if (check != null)
                  Text(
                    check,
                    style: AppTextStyles.body(
                      fontSize: 11.5,
                      color: AppColors.muted,
                    ),
                  ),
              ],
            ),
          ),
          const SizedBox(width: 12),
          Text(
            value,
            style: AppTextStyles.label(
              fontSize: 15,
              color: AppColors.oxblood,
            ),
          ),
        ],
      ),
    );
  }
}
