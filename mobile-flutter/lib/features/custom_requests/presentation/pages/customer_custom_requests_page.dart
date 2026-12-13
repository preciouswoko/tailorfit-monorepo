import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/custom_request_entities.dart';
import '../state/custom_requests_providers.dart';

/// List of the signed-in customer's custom design requests (`/customer/custom-requests`).
class CustomerCustomRequestsPage extends ConsumerStatefulWidget {
  const CustomerCustomRequestsPage({super.key});

  @override
  ConsumerState<CustomerCustomRequestsPage> createState() =>
      _CustomerCustomRequestsPageState();
}

class _CustomerCustomRequestsPageState
    extends ConsumerState<CustomerCustomRequestsPage> {
  final _scrollController = ScrollController();

  @override
  void initState() {
    super.initState();
    _scrollController.addListener(_onScroll);
  }

  @override
  void dispose() {
    _scrollController
      ..removeListener(_onScroll)
      ..dispose();
    super.dispose();
  }

  void _onScroll() {
    if (!_scrollController.hasClients) return;
    if (_scrollController.position.pixels >=
        _scrollController.position.maxScrollExtent - 240) {
      ref.read(customerCustomRequestsProvider.notifier).loadMore();
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(customerCustomRequestsProvider);
    final controller = ref.read(customerCustomRequestsProvider.notifier);

    return Scaffold(
      appBar: AppBar(
        title: const Text('My custom designs'),
        actions: [
          TextButton.icon(
            key: const Key('my_requests_new_button'),
            onPressed: () => context.push('/customer/custom-requests/new'),
            icon: const Icon(Icons.add, color: AppColors.champagne, size: 18),
            label: Text(
              'New',
              style: AppTextStyles.label(color: AppColors.champagne),
            ),
          ),
        ],
      ),
      body: _buildBody(context, state, controller),
    );
  }

  Widget _buildBody(
    BuildContext context,
    CustomerCustomRequestsState state,
    CustomerCustomRequestsController controller,
  ) {
    if (state.error != null && !state.hasLoaded) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.refresh(),
      );
    }
    if (!state.hasLoaded && state.isLoading) {
      return const RingTLoadingView(message: 'Loading your design requests...');
    }
    if (state.items.isEmpty) {
      return EmptyStateView(
        icon: Icons.design_services_outlined,
        title: 'No custom designs yet',
        message:
            'Drop a design photo, tell tailors if you have material, and compare their quotes.',
        actionLabel: 'Drop a design',
        onAction: () => context.push('/customer/custom-requests/new'),
      );
    }

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.refresh(),
      child: ListView.separated(
        controller: _scrollController,
        padding: const EdgeInsets.all(16),
        itemCount: state.items.length + (state.isLoadingMore ? 1 : 0),
        separatorBuilder: (_, __) => const SizedBox(height: 12),
        itemBuilder: (context, index) {
          if (index >= state.items.length) {
            return const Padding(
              padding: EdgeInsets.symmetric(vertical: 16),
              child: Center(child: RingTLoader(size: 32)),
            );
          }
          final item = state.items[index];
          return _RequestSummaryCard(
            item: item,
            onTap: () async {
              await context
                  .push('/customer/custom-requests/${item.requestId}');
              if (mounted) controller.refresh(silent: true);
            },
          );
        },
      ),
    );
  }
}

class _RequestSummaryCard extends StatelessWidget {
  final CustomRequestSummary item;
  final VoidCallback onTap;

  const _RequestSummaryCard({required this.item, required this.onTap});

  Color _statusColor(CustomRequestStatus status) => switch (status) {
        CustomRequestStatus.open => AppColors.gold,
        CustomRequestStatus.awarded => AppColors.success,
        CustomRequestStatus.draft => AppColors.muted,
        CustomRequestStatus.closed || CustomRequestStatus.expired =>
          AppColors.error,
      };

  @override
  Widget build(BuildContext context) {
    final statusColor = _statusColor(item.status);
    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('custom_request_card_${item.requestId}'),
        borderRadius: BorderRadius.circular(14),
        onTap: onTap,
        child: Padding(
          padding: const EdgeInsets.all(14),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              ClipRRect(
                borderRadius: BorderRadius.circular(10),
                child: SizedBox(
                  width: 72,
                  height: 72,
                  child: item.coverPhotoUrl != null
                      ? LazyNetworkImage(
                          url: item.coverPhotoUrl!,
                          fit: BoxFit.cover,
                        )
                      : Container(
                          color: AppColors.ivory,
                          child: const Icon(
                            Icons.design_services_outlined,
                            color: AppColors.muted,
                          ),
                        ),
                ),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Text(
                            item.title,
                            style: AppTextStyles.heading(fontSize: 16),
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                          ),
                        ),
                        const SizedBox(width: 8),
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 8,
                            vertical: 3,
                          ),
                          decoration: BoxDecoration(
                            color: statusColor.withValues(alpha: 0.14),
                            borderRadius: BorderRadius.circular(20),
                          ),
                          child: Text(
                            item.status.label,
                            style: AppTextStyles.label(
                              fontSize: 11,
                              color: statusColor,
                            ),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 6),
                    Wrap(
                      spacing: 8,
                      runSpacing: 4,
                      children: [
                        Text(
                          item.hasMaterial
                              ? 'You have material'
                              : 'Tailor supplies material',
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                        ),
                        Text(
                          '• ${item.city}',
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 8),
                    Row(
                      children: [
                        Icon(
                          Icons.format_quote_rounded,
                          size: 15,
                          color: item.quoteCount > 0
                              ? AppColors.oxblood
                              : AppColors.muted,
                        ),
                        const SizedBox(width: 4),
                        Text(
                          '${item.quoteCount} ${item.quoteCount == 1 ? 'quote' : 'quotes'}',
                          style: AppTextStyles.label(
                            fontSize: 12.5,
                            color: item.quoteCount > 0
                                ? AppColors.oxblood
                                : AppColors.muted,
                          ),
                        ),
                        const SizedBox(width: 12),
                        Text(
                          '${item.matchedTailorCount} tailors matched',
                          style: AppTextStyles.body(
                            fontSize: 12,
                            color: AppColors.muted,
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
