import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/tailor_order_entities.dart';
import '../state/tailor_orders_providers.dart';

/// Tailor Studio Orders queue: New (with count badge), In progress, Completed,
/// Cancelled, with infinite scroll and pull-to-refresh.
class TailorOrdersPage extends ConsumerStatefulWidget {
  const TailorOrdersPage({super.key});

  @override
  ConsumerState<TailorOrdersPage> createState() => _TailorOrdersPageState();
}

class _TailorOrdersPageState extends ConsumerState<TailorOrdersPage> {
  final ScrollController _scrollController = ScrollController();

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
  }

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 240) {
      ref.read(tailorOrdersQueueControllerProvider.notifier).loadMore();
    }
  }

  @override
  void dispose() {
    _scrollController
      ..removeListener(_onScroll)
      ..dispose();
    super.dispose();
  }

  Future<void> _openOrder(OrderSummary order) async {
    await context.push('/tailor/orders/${order.orderId}');
    if (!mounted) return;
    await ref
        .read(tailorOrdersQueueControllerProvider.notifier)
        .refresh(silent: true);
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(tailorOrdersQueueControllerProvider);
    final controller = ref.read(tailorOrdersQueueControllerProvider.notifier);

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
          child: InkWell(
            key: const Key('tailor_orders_custom_requests_banner'),
            borderRadius: BorderRadius.circular(14),
            onTap: () => context.push('/tailor/custom-requests'),
            child: Container(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
              decoration: BoxDecoration(
                color: AppColors.oxblood,
                borderRadius: BorderRadius.circular(14),
              ),
              child: Row(
                children: [
                  const Icon(
                    Icons.design_services_outlined,
                    color: AppColors.champagne,
                    size: 22,
                  ),
                  const SizedBox(width: 12),
                  Expanded(
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Text(
                          'Custom design requests',
                          style: AppTextStyles.heading(
                            fontSize: 15,
                            color: AppColors.champagne,
                          ),
                        ),
                        Text(
                          'Check customer designs & send your quote',
                          style: AppTextStyles.body(
                            fontSize: 12,
                            color: AppColors.ivory,
                          ),
                        ),
                      ],
                    ),
                  ),
                  const Icon(
                    Icons.chevron_right_rounded,
                    color: AppColors.champagne,
                  ),
                ],
              ),
            ),
          ),
        ),
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
          child: SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: [
                for (final segment in TailorOrderSegment.values) ...[
                  _SegmentChip(
                    segment: segment,
                    selected: state.activeSegment == segment,
                    badgeCount: segment == TailorOrderSegment.newOrders
                        ? state.newCount
                        : null,
                    onTap: () => controller.selectSegment(segment),
                  ),
                  const SizedBox(width: 8),
                ],
              ],
            ),
          ),
        ),
        Expanded(
          child: _buildBody(state, controller),
        ),
      ],
    );
  }

  Widget _buildBody(
    TailorOrdersQueueState state,
    TailorOrdersQueueController controller,
  ) {
    if (state.error != null && !state.hasLoaded) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.refresh(),
      );
    }
    if (!state.hasLoaded && state.isLoading) {
      return const RingTLoadingView(message: 'Loading orders...');
    }

    final items = state.visibleItems;
    if (items.isEmpty) {
      return RefreshIndicator(
        color: AppColors.oxblood,
        onRefresh: () => controller.refresh(silent: true),
        child: ListView(
          physics: const AlwaysScrollableScrollPhysics(),
          children: [
            const SizedBox(height: 96),
            EmptyStateView(
              icon: Icons.checkroom_outlined,
              title: _emptyTitle(state.activeSegment),
              message: _emptyMessage(state.activeSegment),
            ),
          ],
        ),
      );
    }

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.refresh(silent: true),
      child: ListView.separated(
        controller: _scrollController,
        physics: const AlwaysScrollableScrollPhysics(),
        padding: const EdgeInsets.fromLTRB(16, 8, 16, 24),
        itemCount: items.length + (state.isLoadingMore ? 1 : 0),
        separatorBuilder: (_, __) => const SizedBox(height: 10),
        itemBuilder: (context, index) {
          if (index == items.length) {
            return const Padding(
              padding: EdgeInsets.symmetric(vertical: 16),
              child: Center(
                child: SizedBox(
                  width: 36,
                  height: 36,
                  child: RingTLoadingView(),
                ),
              ),
            );
          }
          final order = items[index];
          return _OrderRowCard(
            order: order,
            onTap: () => _openOrder(order),
          );
        },
      ),
    );
  }

  static String _emptyTitle(TailorOrderSegment segment) => switch (segment) {
        TailorOrderSegment.newOrders => 'No new orders right now',
        TailorOrderSegment.inProgress => 'No orders in progress',
        TailorOrderSegment.completed => 'No completed orders yet',
        TailorOrderSegment.cancelled => 'No cancelled orders',
      };

  static String _emptyMessage(TailorOrderSegment segment) => switch (segment) {
        TailorOrderSegment.newOrders =>
          'New customer orders waiting for your response will appear here.',
        TailorOrderSegment.inProgress =>
          'Accepted and active garments will show here as you work through each stage.',
        TailorOrderSegment.completed =>
          'Finished garments confirmed by customers will appear here.',
        TailorOrderSegment.cancelled =>
          'Declined or cancelled orders appear here.',
      };
}

class _SegmentChip extends StatelessWidget {
  final TailorOrderSegment segment;
  final bool selected;
  final int? badgeCount;
  final VoidCallback onTap;

  const _SegmentChip({
    required this.segment,
    required this.selected,
    required this.badgeCount,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return ChoiceChip(
      key: Key('orders_segment_${segment.queryValue}'),
      selected: selected,
      onSelected: (_) => onTap(),
      selectedColor: AppColors.oxblood,
      backgroundColor: AppColors.card,
      side: BorderSide(
        color: selected ? AppColors.oxblood : AppColors.border,
      ),
      label: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Text(
            segment.label,
            style: AppTextStyles.label(
              color: selected ? AppColors.ivory : AppColors.ink,
              fontSize: 13,
            ),
          ),
          if (badgeCount != null && badgeCount! > 0) ...[
            const SizedBox(width: 6),
            Container(
              key: const Key('orders_new_count_badge'),
              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 1),
              decoration: BoxDecoration(
                color: selected ? AppColors.champagne : AppColors.oxblood,
                borderRadius: BorderRadius.circular(10),
              ),
              child: Text(
                '$badgeCount',
                style: AppTextStyles.label(
                  color: selected ? AppColors.oxblood : AppColors.ivory,
                  fontSize: 11,
                ),
              ),
            ),
          ],
        ],
      ),
    );
  }
}

class _OrderRowCard extends StatelessWidget {
  final OrderSummary order;
  final VoidCallback onTap;

  const _OrderRowCard({
    required this.order,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final placed = _formatShortDate(order.placedAtUtc.toLocal());
    final completion = order.completionDate != null
        ? _formatShortDate(order.completionDate!)
        : null;

    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('tailor_order_row_${order.orderId}'),
        borderRadius: BorderRadius.circular(16),
        onTap: onTap,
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
                      order.title,
                      style: AppTextStyles.heading(fontSize: 17),
                    ),
                  ),
                  const SizedBox(width: 12),
                  Text(
                    CurrencyFormatter.formatNaira(order.priceMinor),
                    style: AppTextStyles.label(
                      color: AppColors.oxblood,
                      fontSize: 15,
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              _OrderStatusPill(status: order.status),
              const SizedBox(height: 10),
              Row(
                children: [
                  const Icon(
                    Icons.calendar_today_outlined,
                    size: 14,
                    color: AppColors.muted,
                  ),
                  const SizedBox(width: 6),
                  Text(
                    'Placed $placed',
                    style: AppTextStyles.body(
                      fontSize: 12.5,
                      color: AppColors.muted,
                    ),
                  ),
                  if (completion != null) ...[
                    const SizedBox(width: 14),
                    const Icon(
                      Icons.event_available_outlined,
                      size: 14,
                      color: AppColors.gold,
                    ),
                    const SizedBox(width: 4),
                    Expanded(
                      child: Text(
                        'Due $completion',
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.ink,
                          fontWeight: FontWeight.w600,
                        ),
                        overflow: TextOverflow.ellipsis,
                      ),
                    ),
                  ],
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _OrderStatusPill extends StatelessWidget {
  final OrderStatus status;

  const _OrderStatusPill({required this.status});

  @override
  Widget build(BuildContext context) {
    final (bg, fg) = switch (status) {
      OrderStatus.placed => (
          AppColors.gold.withValues(alpha: 0.16),
          AppColors.oxblood,
        ),
      OrderStatus.disputed || OrderStatus.cancelled => (
          AppColors.error.withValues(alpha: 0.12),
          AppColors.error,
        ),
      OrderStatus.rework => (
          const Color(0xFFFFF3CD),
          const Color(0xFF7A4E00),
        ),
      OrderStatus.completed || OrderStatus.delivered => (
          const Color(0xFFE6F4EA),
          const Color(0xFF1E6B3A),
        ),
      _ => (
          AppColors.champagne.withValues(alpha: 0.28),
          AppColors.oxblood,
        ),
    };

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
      decoration: BoxDecoration(
        color: bg,
        borderRadius: BorderRadius.circular(20),
      ),
      child: Text(
        status.plainLabel,
        style: AppTextStyles.label(color: fg, fontSize: 12),
      ),
    );
  }
}

String _formatShortDate(DateTime date) {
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
  return '${date.day} ${months[date.month - 1]} ${date.year}';
}
