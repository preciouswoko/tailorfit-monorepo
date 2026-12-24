import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/services/customer_order_stepper.dart';

/// Displays the full order timeline newest-first, with timestamp, actor, and reason.
class OrderTimelineCard extends StatelessWidget {
  final List<OrderEvent> events;
  final DeliveryMethod deliveryMethod;

  const OrderTimelineCard({
    super.key,
    required this.events,
    required this.deliveryMethod,
  });

  @override
  Widget build(BuildContext context) {
    final newestFirst = events.reversed.toList();

    return Card(
      key: const Key('customer_order_timeline_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Timeline', style: AppTextStyles.heading(fontSize: 17)),
            const SizedBox(height: 12),
            if (newestFirst.isEmpty)
              Text(
                'No updates recorded yet.',
                style:
                    AppTextStyles.body(fontSize: 13.5, color: AppColors.muted),
              )
            else
              for (var i = 0; i < newestFirst.length; i++) ...[
                _TimelineEventRow(
                  event: newestFirst[i],
                  deliveryMethod: deliveryMethod,
                ),
                if (i != newestFirst.length - 1)
                  const Divider(height: 20, color: AppColors.border),
              ],
          ],
        ),
      ),
    );
  }
}

class _TimelineEventRow extends StatelessWidget {
  final OrderEvent event;
  final DeliveryMethod deliveryMethod;

  const _TimelineEventRow({
    required this.event,
    required this.deliveryMethod,
  });

  static String _actorLabel(OrderActor actor) => switch (actor) {
        OrderActor.customer => 'You',
        OrderActor.tailor => 'Tailor',
        OrderActor.rider => 'Rider',
        OrderActor.admin => 'TailorFit Support',
        OrderActor.system => 'System',
      };

  @override
  Widget build(BuildContext context) {
    final reason = event.reason?.trim() ?? '';
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Expanded(
              child: Text(
                customerOrderStatusLabel(
                  event.toStatus,
                  deliveryMethod: deliveryMethod,
                ),
                style: AppTextStyles.label(fontSize: 14, color: AppColors.ink),
              ),
            ),
            const SizedBox(width: 8),
            Text(
              _formatTimestamp(event.occurredAtUtc.toLocal()),
              style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
            ),
          ],
        ),
        const SizedBox(height: 2),
        Text(
          'By ${event.actorLabel(_actorLabel(event.actor))}',
          style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
        ),
        if (reason.isNotEmpty) ...[
          const SizedBox(height: 4),
          Text(
            reason,
            style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
          ),
        ],
      ],
    );
  }
}

String _formatTimestamp(DateTime date) {
  const months = [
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
  final hh = date.hour.toString().padLeft(2, '0');
  final mm = date.minute.toString().padLeft(2, '0');
  return '${date.day} ${months[date.month - 1]} ${date.year}, $hh:$mm';
}
