import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/custom_request_entities.dart';
import '../state/custom_requests_providers.dart';

/// Tailor board of open custom design requests matched to them (`/tailor/custom-requests`).
class TailorCustomRequestsBoardPage extends ConsumerStatefulWidget {
  const TailorCustomRequestsBoardPage({super.key});

  @override
  ConsumerState<TailorCustomRequestsBoardPage> createState() =>
      _TailorCustomRequestsBoardPageState();
}

class _TailorCustomRequestsBoardPageState
    extends ConsumerState<TailorCustomRequestsBoardPage> {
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
      ref.read(tailorCustomBoardProvider.notifier).loadMore();
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(tailorCustomBoardProvider);
    final controller = ref.read(tailorCustomBoardProvider.notifier);

    return Scaffold(
      appBar: AppBar(title: const Text('Custom design requests')),
      body: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 8),
            child: SingleChildScrollView(
              scrollDirection: Axis.horizontal,
              child: Row(
                children: [
                  for (final filter in TailorBoardFilter.values) ...[
                    ChoiceChip(
                      key: Key('tailor_board_filter_${filter.name}'),
                      label: Text(filter.label),
                      selected: state.filter == filter,
                      selectedColor: AppColors.oxblood,
                      backgroundColor: AppColors.card,
                      side: const BorderSide(color: AppColors.border),
                      labelStyle: AppTextStyles.label(
                        fontSize: 12.5,
                        color: state.filter == filter
                            ? AppColors.champagne
                            : AppColors.ink,
                      ),
                      onSelected: (_) => controller.setFilter(filter),
                    ),
                    const SizedBox(width: 8),
                  ],
                ],
              ),
            ),
          ),
          Expanded(child: _buildBody(context, state, controller)),
        ],
      ),
    );
  }

  Widget _buildBody(
    BuildContext context,
    TailorCustomBoardState state,
    TailorCustomBoardController controller,
  ) {
    if (state.error != null && !state.hasLoaded) {
      final err = state.error!;
      if (err is ConflictFailure) {
        return EmptyStateView(
          icon: Icons.verified_user_outlined,
          title: 'Studio verification required',
          message: err.message,
          actionLabel: 'Open verification',
          onAction: () => context.push('/tailor/kyc'),
        );
      }
      return ErrorStateView(
        error: err,
        onRetry: () => controller.refresh(),
      );
    }
    if (!state.hasLoaded && state.isLoading) {
      return const RingTLoadingView(message: 'Loading matched requests...');
    }
    if (state.items.isEmpty) {
      return EmptyStateView(
        icon: Icons.design_services_outlined,
        title: 'No matching requests right now',
        message:
            'When nearby customers drop a custom design that fits your studio, it will appear here so you can send a quote.',
        actionLabel: 'Refresh',
        onAction: () => controller.refresh(),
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
          return _BoardRequestCard(
            item: item,
            onTap: () async {
              await context.push('/tailor/custom-requests/${item.requestId}');
              if (mounted) controller.refresh(silent: true);
            },
          );
        },
      ),
    );
  }
}

class _BoardRequestCard extends StatelessWidget {
  final TailorCustomRequestItem item;
  final VoidCallback onTap;

  const _BoardRequestCard({required this.item, required this.onTap});

  @override
  Widget build(BuildContext context) {
    return Card(
      margin: EdgeInsets.zero,
      child: InkWell(
        key: Key('tailor_board_card_${item.requestId}'),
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
                  width: 78,
                  height: 78,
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
                    Text(
                      item.title,
                      style: AppTextStyles.heading(fontSize: 16),
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                    ),
                    const SizedBox(height: 4),
                    Text(
                      item.description,
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.muted,
                      ),
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                    ),
                    const SizedBox(height: 8),
                    Wrap(
                      spacing: 8,
                      runSpacing: 4,
                      children: [
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 8,
                            vertical: 3,
                          ),
                          decoration: BoxDecoration(
                            color: AppColors.champagne.withValues(alpha: 0.25),
                            borderRadius: BorderRadius.circular(20),
                          ),
                          child: Text(
                            item.hasMaterial
                                ? 'Customer has material'
                                : 'Needs material',
                            style: AppTextStyles.label(
                              fontSize: 11,
                              color: AppColors.oxblood,
                            ),
                          ),
                        ),
                        Text(
                          '${item.city} • ${item.distanceKm.toStringAsFixed(1)} km',
                          style: AppTextStyles.body(
                            fontSize: 12,
                            color: AppColors.muted,
                          ),
                        ),
                      ],
                    ),
                    if (item.hasQuoted && item.myQuote != null) ...[
                      const SizedBox(height: 8),
                      Text(
                        'Your quote: ${CurrencyFormatter.formatNaira(item.myQuote!.priceMinor)} • ${item.myQuote!.turnaroundDays} days',
                        style: AppTextStyles.label(
                          fontSize: 12,
                          color: AppColors.success,
                        ),
                      ),
                    ],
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
