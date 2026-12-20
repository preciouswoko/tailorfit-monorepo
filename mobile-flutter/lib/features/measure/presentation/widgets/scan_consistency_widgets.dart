import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';

/// Shown when a scan doesn't match the person's recent scans (T39): the
/// consistency score, why, and how to take a better retake. The Retake Scan
/// button sits with the page's other actions.
class ScanRetakeCard extends StatelessWidget {
  final ScanResult result;

  const ScanRetakeCard({super.key, required this.result});

  @override
  Widget build(BuildContext context) {
    final score = result.consistencyScore;
    return Container(
      key: const Key('scan-retake-card'),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: AppColors.errorSurface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: AppColors.error.withValues(alpha: 0.5)),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              const Icon(Icons.replay, color: AppColors.error, size: 20),
              const SizedBox(width: 8),
              Expanded(
                child: Text(
                  'Please retake your scan',
                  style: AppTextStyles.label(
                    fontSize: 16,
                    color: AppColors.error,
                  ),
                ),
              ),
              if (score != null)
                Text(
                  '$score/100',
                  style: AppTextStyles.label(
                    fontSize: 14,
                    color: AppColors.error,
                  ),
                ),
            ],
          ),
          const SizedBox(height: 8),
          Text(
            "This scan doesn't match your earlier scans closely enough.",
            style: AppTextStyles.body(fontSize: 14),
          ),
          for (final reason in result.retakeReasons)
            Padding(
              padding: const EdgeInsets.only(top: 6),
              child: Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text('•  ', style: AppTextStyles.body(fontSize: 14)),
                  Expanded(
                    child:
                        Text(reason, style: AppTextStyles.body(fontSize: 14)),
                  ),
                ],
              ),
            ),
          const SizedBox(height: 10),
          Text(
            'For the retake: wear fitted clothes, stand in good light against '
            'a plain wall, keep your arms slightly away from your body, and '
            'check the height you enter. This scan did not use up one of '
            'your monthly scans.',
            style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
          ),
        ],
      ),
    );
  }
}

/// A one-line consistency score for a scan that agrees with earlier scans.
class ScanConsistencyNote extends StatelessWidget {
  final int score;

  const ScanConsistencyNote({super.key, required this.score});

  @override
  Widget build(BuildContext context) {
    return Row(
      key: const Key('scan-consistency-note'),
      children: [
        const Icon(Icons.check_circle_outline,
            color: AppColors.success, size: 18),
        const SizedBox(width: 6),
        Expanded(
          child: Text(
            'Consistency $score/100: this scan matches your earlier scans.',
            style: AppTextStyles.body(fontSize: 13, color: AppColors.success),
          ),
        ),
      ],
    );
  }
}

/// Compact chip shown on scan rows in measurement version history (T39a).
class ScanConsistencyChip extends StatelessWidget {
  final ScanResult result;

  const ScanConsistencyChip({super.key, required this.result});

  @override
  Widget build(BuildContext context) {
    final score = result.consistencyScore;
    final bool isFirst = score == null;
    final bool isGood = !isFirst && score >= ScanResult.retakeBelow;

    final Color foreground = isFirst
        ? AppColors.muted
        : isGood
            ? AppColors.success
            : AppColors.error;
    final Color background = isFirst
        ? AppColors.ivory
        : isGood
            ? AppColors.success.withValues(alpha: 0.12)
            : AppColors.errorSurface;
    final Color borderColor = isFirst
        ? AppColors.border
        : isGood
            ? AppColors.success.withValues(alpha: 0.45)
            : AppColors.error.withValues(alpha: 0.5);

    return Container(
      key: Key('scan-consistency-chip-${result.scanId}'),
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(
        color: background,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: borderColor),
      ),
      child: Text(
        isFirst ? 'First scan' : 'Consistency $score/100',
        style: AppTextStyles.label(
          color: foreground,
          fontSize: 11,
        ),
      ),
    );
  }
}
