import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/measurement_entities.dart';
import '../state/measure_providers.dart';

/// Shows when the customer's measurements are due for a retake
/// (`GET /api/measurements/reminder`) and lets them turn reminders on or off
/// (`PUT /api/measurements/reminder`). Hidden while loading or on error, so it
/// never blocks the Measure tab.
class MeasurementReminderCard extends ConsumerStatefulWidget {
  final VoidCallback onUpdate;

  const MeasurementReminderCard({super.key, required this.onUpdate});

  @override
  ConsumerState<MeasurementReminderCard> createState() =>
      _MeasurementReminderCardState();
}

class _MeasurementReminderCardState
    extends ConsumerState<MeasurementReminderCard> {
  bool _saving = false;

  Future<void> _setEnabled(bool enabled) async {
    setState(() => _saving = true);
    try {
      await ref.read(measurementRepositoryProvider).setReminderEnabled(enabled);
      ref.invalidate(measurementReminderProvider);
    } catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text(
            e is AppFailure ? e.message : "Couldn't change your reminder.",
          ),
        ),
      );
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final reminder = ref.watch(measurementReminderProvider).valueOrNull;
    if (reminder == null || reminder.lastMeasuredAtUtc == null) {
      return const SizedBox.shrink();
    }

    return Card(
      color:
          reminder.isDue ? AppColors.champagne.withValues(alpha: 0.25) : null,
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 14, 8, 10),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Icon(
                  reminder.isDue
                      ? Icons.notification_important_outlined
                      : Icons.event_repeat_outlined,
                  color: AppColors.oxblood,
                  size: 20,
                ),
                const SizedBox(width: 10),
                Expanded(
                  child: Text(
                    reminder.isDue
                        ? 'Time to update your measurements'
                        : 'Retake reminder',
                    style: AppTextStyles.label(fontSize: 15),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Padding(
              padding: const EdgeInsets.only(right: 8),
              child: Text(
                describe(reminder),
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
            ),
            if (reminder.isDue)
              Align(
                alignment: Alignment.centerLeft,
                child: TextButton.icon(
                  onPressed: widget.onUpdate,
                  icon: const Icon(Icons.edit_outlined, size: 18),
                  label: const Text('Update Measurements'),
                ),
              ),
            if (reminder.serviceEnabled)
              SwitchListTile.adaptive(
                contentPadding: EdgeInsets.zero,
                dense: true,
                title: Text(
                  'Remind me to retake',
                  style: AppTextStyles.body(fontSize: 14),
                ),
                value: reminder.enabled,
                onChanged: _saving ? null : _setEnabled,
              ),
          ],
        ),
      ),
    );
  }

  /// Plain-language summary of the reminder, in the device's local time.
  static String describe(MeasurementReminder reminder) {
    final last = _formatDate(reminder.lastMeasuredAtUtc!);
    final months = (reminder.intervalDays / 30).round();
    final every =
        months <= 1 ? '${reminder.intervalDays} days' : '$months months';
    if (reminder.isDue) {
      return 'Last updated $last. Bodies change, so we suggest a fresh set every $every to keep your fit right.';
    }
    final due = _formatDate(reminder.dueAtUtc!);
    return 'Last updated $last. We suggest updating every $every, so your next retake is due $due.';
  }

  static const _months = [
    'Jan',
    'Feb',
    'Mar',
    'Apr',
    'May',
    'Jun',
    'Jul',
    'Aug',
    'Sep',
    'Oct',
    'Nov',
    'Dec',
  ];

  static String _formatDate(DateTime utc) {
    final local = utc.toLocal();
    return '${local.day} ${_months[local.month - 1]} ${local.year}';
  }
}
