import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../state/catalogue_providers.dart';
import '../widgets/design_card.dart';

class TailorProfilePage extends ConsumerStatefulWidget {
  final String tailorId;

  const TailorProfilePage({super.key, required this.tailorId});

  @override
  ConsumerState<TailorProfilePage> createState() => _TailorProfilePageState();
}

class _TailorProfilePageState extends ConsumerState<TailorProfilePage> {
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
    final pos = _scrollController.position;
    if (pos.pixels >= pos.maxScrollExtent - 280) {
      ref
          .read(tailorDesignsControllerProvider(widget.tailorId).notifier)
          .loadNextPage();
    }
  }

  @override
  Widget build(BuildContext context) {
    final profileAsync = ref.watch(tailorProfileProvider(widget.tailorId));
    final designsState =
        ref.watch(tailorDesignsControllerProvider(widget.tailorId));

    return Scaffold(
      appBar: AppBar(title: const Text('Tailor Profile')),
      body: profileAsync.when(
        loading: () =>
            const RingTLoadingView(message: 'Loading tailor profile...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () {
            ref.invalidate(tailorProfileProvider(widget.tailorId));
            ref
                .read(tailorDesignsControllerProvider(widget.tailorId).notifier)
                .refresh();
          },
        ),
        data: (profile) {
          return RefreshIndicator(
            color: AppColors.oxblood,
            onRefresh: () async {
              ref.invalidate(tailorProfileProvider(widget.tailorId));
              await Future.wait([
                ref.read(tailorProfileProvider(widget.tailorId).future),
                ref
                    .read(
                      tailorDesignsControllerProvider(widget.tailorId).notifier,
                    )
                    .refresh(),
              ]);
            },
            child: CustomScrollView(
              controller: _scrollController,
              slivers: [
                SliverToBoxAdapter(
                  child: Container(
                    color: AppColors.oxblood,
                    padding: const EdgeInsets.fromLTRB(20, 20, 20, 24),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Container(
                          padding: const EdgeInsets.symmetric(
                            horizontal: 10,
                            vertical: 4,
                          ),
                          decoration: BoxDecoration(
                            color: AppColors.champagne.withValues(alpha: 0.2),
                            borderRadius: BorderRadius.circular(12),
                          ),
                          child: Row(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const Icon(
                                Icons.verified,
                                size: 14,
                                color: AppColors.champagne,
                              ),
                              const SizedBox(width: 4),
                              Text(
                                'Verified Tailor',
                                style: AppTextStyles.label(
                                  fontSize: 11,
                                  color: AppColors.champagne,
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                            ],
                          ),
                        ),
                        const SizedBox(height: 10),
                        Text(
                          profile.businessName,
                          style: AppTextStyles.heading(
                            fontSize: 26,
                            color: AppColors.ivory,
                          ),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          profile.locationLabel,
                          style: AppTextStyles.body(
                            fontSize: 14,
                            color: AppColors.champagne,
                          ),
                        ),
                        const SizedBox(height: 12),
                        Wrap(
                          spacing: 12,
                          runSpacing: 8,
                          children: [
                            _HeaderBadge(
                              icon: Icons.payments_outlined,
                              label: '${profile.priceBand.displayLabel} tier',
                            ),
                            _HeaderBadge(
                              icon: Icons.schedule_outlined,
                              label: '${profile.leadTimeDays} days lead time',
                            ),
                          ],
                        ),
                      ],
                    ),
                  ),
                ),
                if (profile.bio != null && profile.bio!.trim().isNotEmpty)
                  SliverToBoxAdapter(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(20, 18, 20, 4),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Text(
                            'About',
                            style: AppTextStyles.heading(fontSize: 18),
                          ),
                          const SizedBox(height: 6),
                          Text(
                            profile.bio!.trim(),
                            style: AppTextStyles.body(
                              fontSize: 14,
                              color: AppColors.ink,
                            ),
                          ),
                        ],
                      ),
                    ),
                  ),
                if (profile.photos.isNotEmpty) ...[
                  SliverToBoxAdapter(
                    child: Padding(
                      padding: const EdgeInsets.fromLTRB(20, 18, 20, 10),
                      child: Text(
                        'Atelier & Portfolio',
                        style: AppTextStyles.heading(fontSize: 18),
                      ),
                    ),
                  ),
                  SliverToBoxAdapter(
                    child: SizedBox(
                      height: 120,
                      child: ListView.separated(
                        scrollDirection: Axis.horizontal,
                        padding: const EdgeInsets.symmetric(horizontal: 20),
                        itemCount: profile.photos.length,
                        separatorBuilder: (_, __) => const SizedBox(width: 10),
                        itemBuilder: (_, index) => LazyNetworkImage(
                          url: profile.photos[index].url,
                          width: 150,
                          height: 120,
                          borderRadius: BorderRadius.circular(12),
                        ),
                      ),
                    ),
                  ),
                ],
                SliverToBoxAdapter(
                  child: Padding(
                    padding: const EdgeInsets.fromLTRB(20, 22, 20, 10),
                    child: Text(
                      'Designs',
                      style: AppTextStyles.heading(fontSize: 20),
                    ),
                  ),
                ),
                if (designsState.isLoadingInitial)
                  const SliverToBoxAdapter(
                    child: Padding(
                      padding: EdgeInsets.symmetric(vertical: 32),
                      child: RingTLoadingView(message: 'Loading designs...'),
                    ),
                  )
                else if (designsState.error != null &&
                    designsState.items.isEmpty)
                  SliverToBoxAdapter(
                    child: ErrorStateView(
                      error: designsState.error!,
                      onRetry: () => ref
                          .read(
                            tailorDesignsControllerProvider(widget.tailorId)
                                .notifier,
                          )
                          .refresh(),
                    ),
                  )
                else if (designsState.items.isEmpty)
                  const SliverToBoxAdapter(
                    child: EmptyStateView(
                      icon: Icons.checkroom_outlined,
                      title: 'No designs published yet',
                      message: 'This tailor has not published any designs yet.',
                    ),
                  )
                else ...[
                  SliverPadding(
                    padding: const EdgeInsets.fromLTRB(16, 0, 16, 16),
                    sliver: SliverGrid(
                      delegate: SliverChildBuilderDelegate(
                        (context, index) {
                          final design = designsState.items[index];
                          return DesignCard(
                            design: design,
                            onTap: () => context.push(
                              '/customer/designs/${design.designId}',
                            ),
                          );
                        },
                        childCount: designsState.items.length,
                      ),
                      gridDelegate:
                          const SliverGridDelegateWithFixedCrossAxisCount(
                        crossAxisCount: 2,
                        mainAxisSpacing: 12,
                        crossAxisSpacing: 12,
                        childAspectRatio: 0.72,
                      ),
                    ),
                  ),
                  if (designsState.isLoadingMore)
                    const SliverToBoxAdapter(
                      child: Padding(
                        padding: EdgeInsets.symmetric(vertical: 16),
                        child: Center(
                          child: RingTLoader(size: 32, darkSurface: false),
                        ),
                      ),
                    )
                  else if (designsState.loadMoreError != null)
                    SliverToBoxAdapter(
                      child: Padding(
                        padding: const EdgeInsets.fromLTRB(16, 0, 16, 20),
                        child: Center(
                          child: TextButton.icon(
                            onPressed: () => ref
                                .read(
                                  tailorDesignsControllerProvider(
                                          widget.tailorId)
                                      .notifier,
                                )
                                .loadNextPage(),
                            icon: const Icon(
                              Icons.refresh,
                              color: AppColors.oxblood,
                            ),
                            label: Text(
                              'Could not load more. Tap to retry.',
                              style: AppTextStyles.label(
                                color: AppColors.oxblood,
                              ),
                            ),
                          ),
                        ),
                      ),
                    ),
                ],
                const SliverToBoxAdapter(child: SizedBox(height: 16)),
              ],
            ),
          );
        },
      ),
    );
  }
}

class _HeaderBadge extends StatelessWidget {
  final IconData icon;
  final String label;

  const _HeaderBadge({required this.icon, required this.label});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 10, vertical: 6),
      decoration: BoxDecoration(
        color: AppColors.oxbloodDeep,
        borderRadius: BorderRadius.circular(10),
      ),
      child: Row(
        mainAxisSize: MainAxisSize.min,
        children: [
          Icon(icon, size: 14, color: AppColors.champagne),
          const SizedBox(width: 6),
          Text(
            label,
            style: AppTextStyles.label(
              fontSize: 12,
              color: AppColors.ivory,
            ),
          ),
        ],
      ),
    );
  }
}
