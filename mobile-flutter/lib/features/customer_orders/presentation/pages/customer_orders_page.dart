import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../cart/presentation/state/cart_providers.dart';
import '../../../cart/presentation/widgets/cart_view.dart';
import '../../../tailor_orders/domain/entities/tailor_order_entities.dart';
import '../../domain/services/customer_order_stepper.dart';
import '../state/customer_orders_list_provider.dart';

/// Customer Orders tab with My cart, Active, Completed and Cancelled segments,
/// infinite scroll, and pull-to-refresh.
class CustomerOrdersPage extends ConsumerStatefulWidget {
  final VoidCallback? onOpenMarket;

  const CustomerOrdersPage({super.key, this.onOpenMarket});

  @override
  ConsumerState<CustomerOrdersPage> createState() => _CustomerOrdersPageState();
}

class _CustomerOrdersPageState extends ConsumerState<CustomerOrdersPage> {
  final ScrollController _scrollController = ScrollController();
  bool _showCart = false;

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
  }

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    final position = _scrollController.position;
    if (position.pixels >= position.maxScrollExtent - 240) {
      ref.read(customerOrdersListControllerProvider.notifier).loadMore();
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
    await context.push('/customer/orders/${order.orderId}');
    if (!mounted) return;
    await ref
        .read(customerOrdersListControllerProvider.notifier)
        .refresh(silent: true);
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(customerOrdersListControllerProvider);
    final controller = ref.read(customerOrdersListControllerProvider.notifier);
    final cartCount =
        ref.watch(cartControllerProvider.select((cart) => cart.items.length));

    return Column(
      children: [
        Padding(
          padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
          child: SingleChildScrollView(
            scrollDirection: Axis.horizontal,
            child: Row(
              children: [
                _CustomerOrderSegmentChip(
                  chipKey: 'cart',
                  label: cartCount == 0 ? 'My cart' : 'My cart ($cartCount)',
                  selected: _showCart,
                  onTap: () => setState(() => _showCart = true),
                ),
                const SizedBox(width: 8),
                for (final segment in CustomerOrderSegment.values) ...[
                  _CustomerOrderSegmentChip(
                    chipKey: segment.queryValue,
                    label: segment.label,
                    selected: !_showCart && state.activeSegment == segment,
                    onTap: () {
                      setState(() => _showCart = false);
                      controller.selectSegment(segment);
                    },
                  ),
                  const SizedBox(width: 8),
                ],
              ],
            ),
          ),
        ),
        Expanded(
          child: _showCart
              ? CartView(
                  browseLabel: 'Browse designs',
                  onBrowse: widget.onOpenMarket,
                )
              : _buildBody(state, controller),
        ),
      ],
    );
  }

  Widget _buildBody(
    CustomerOrdersListState state,
    CustomerOrdersListController controller,
  ) {
    if (state.error != null && !state.hasLoaded) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.refresh(),
      );
    }
    if (!state.hasLoaded && state.isLoading) {
      return const RingTLoadingView(message: 'Loading your orders...');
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
              icon: Icons.receipt_long_outlined,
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
          return _CustomerOrderCard(
            order: order,
            onTap: () => _openOrder(order),
          );
        },
      ),
    );
  }

  static String _emptyTitle(CustomerOrderSegment segment) => switch (segment) {
        CustomerOrderSegment.active => 'No active orders',
        CustomerOrderSegment.completed => 'No completed orders yet',
        CustomerOrderSegment.cancelled => 'No cancelled orders',
      };

  static String _emptyMessage(CustomerOrderSegment segment) =>
      switch (segment) {
        CustomerOrderSegment.active =>
          'Orders in progress, awaiting payment, or with your tailor will appear here.',
        CustomerOrderSegment.completed =>
          'Finished garments you have received will appear here.',
        CustomerOrderSegment.cancelled =>
          'Orders that were declined or cancelled appear here.',
      };
}

class _CustomerOrderSegmentChip extends StatelessWidget {
  final String chipKey;
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _CustomerOrderSegmentChip({
    required this.chipKey,
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return ChoiceChip(
      key: Key('customer_orders_segment_$chipKey'),
      selected: selected,
      onSelected: (_) => onTap(),
      selectedColor: AppColors.oxblood,
      backgroundColor: AppColors.card,
      side: BorderSide(
        color: selected ? AppColors.oxblood : AppColors.border,
      ),
      label: Text(
        label,
        style: AppTextStyles.label(
          color: selected ? AppColors.ivory : AppColors.ink,
          fontSize: 13,
        ),
      ),
    );
  }
}

class _CustomerOrderCard extends StatelessWidget {
  final OrderSummary order;
  final VoidCallback onTap;

  const _CustomerOrderCard({
    required this.order,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    final placed = _formatShortDate(order.placedAtUtc.toLocal());
    final expected = order.completionDate != null
        ? _formatShortDate(order.completionDate!)
        : null;

    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('customer_order_card_${order.orderId}'),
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
              _CustomerOrderStatusPill(status: order.status),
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
                  if (expected != null) ...[
                    const SizedBox(width: 14),
                    const Icon(
                      Icons.event_available_outlined,
                      size: 14,
                      color: AppColors.gold,
                    ),
                    const SizedBox(width: 4),
                    Expanded(
                      child: Text(
                        'Expected $expected',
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

class _CustomerOrderStatusPill extends StatelessWidget {
  final OrderStatus status;

  const _CustomerOrderStatusPill({required this.status});

  @override
  Widget build(BuildContext context) {
    final (bg, fg) = switch (status) {
      OrderStatus.disputed || OrderStatus.cancelled => (
          AppColors.errorSurface,
          AppColors.error,
        ),
      OrderStatus.rework => (
          AppColors.gold.withValues(alpha: 0.18),
          AppColors.oxblood,
        ),
      OrderStatus.completed || OrderStatus.delivered => (
          AppColors.success.withValues(alpha: 0.14),
          AppColors.success,
        ),
      _ => (
          AppColors.champagne.withValues(alpha: 0.3),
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
        customerOrderStatusLabel(status),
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
