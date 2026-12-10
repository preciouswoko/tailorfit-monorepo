import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../state/tailor_studio_providers.dart';

class TailorCataloguePage extends ConsumerStatefulWidget {
  const TailorCataloguePage({super.key});

  @override
  ConsumerState<TailorCataloguePage> createState() =>
      _TailorCataloguePageState();
}

class _TailorCataloguePageState extends ConsumerState<TailorCataloguePage> {
  final _scrollController = ScrollController();
  bool _actionBusy = false;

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
    final max = _scrollController.position.maxScrollExtent;
    if (_scrollController.position.pixels >= max - 240) {
      ref.read(tailorCatalogueControllerProvider.notifier).loadMore();
    }
  }

  Future<void> _openCreateDesign() async {
    final changed = await context.push<bool>('/tailor/catalogue/new');
    if (changed == true && mounted) {
      await ref.read(tailorCatalogueControllerProvider.notifier).refresh();
    }
  }

  Future<void> _openEditDesign(TailorDesign design) async {
    final changed = await context.push<bool>(
      '/tailor/catalogue/${design.designId}',
      extra: design,
    );
    if (changed == true && mounted) {
      await ref.read(tailorCatalogueControllerProvider.notifier).refresh();
    }
  }

  Future<void> _togglePublish(TailorDesign design) async {
    setState(() => _actionBusy = true);
    try {
      final repo = ref.read(tailorStudioRepositoryProvider);
      if (design.isPublished) {
        await repo.unpublishDesign(design.designId);
        if (!mounted) return;
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
              content: Text('Design hidden and moved back to Draft.')),
        );
      } else {
        await repo.publishDesign(design.designId);
        if (!mounted) return;
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Design published.')),
        );
      }
      await ref.read(tailorCatalogueControllerProvider.notifier).refresh();
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _actionBusy = false);
    }
  }

  Future<void> _archiveDesign(TailorDesign design) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Archive "${design.title}"?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: const Text(
          'Customers stop seeing it; past orders keep their copy.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Archive'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() => _actionBusy = true);
    try {
      await ref
          .read(tailorStudioRepositoryProvider)
          .archiveDesign(design.designId);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Design archived.')),
      );
      await ref.read(tailorCatalogueControllerProvider.notifier).refresh();
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _actionBusy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final filter = ref.watch(tailorDesignFilterProvider);
    final state = ref.watch(tailorCatalogueControllerProvider);

    return LoadingOverlay(
      isLoading: _actionBusy,
      message: 'Updating catalogue…',
      child: Column(
        children: [
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 4),
            child: Container(
              width: double.infinity,
              padding: const EdgeInsets.all(12),
              decoration: BoxDecoration(
                color: AppColors.card,
                borderRadius: BorderRadius.circular(12),
                border: Border.all(color: AppColors.border),
              ),
              child: Text(
                'A Published design is visible to customers only while your tailor profile is Verified. Setting Available off keeps it visible, but it cannot be ordered.',
                style: AppTextStyles.body(
                  color: AppColors.muted,
                  fontSize: 12.5,
                ),
              ),
            ),
          ),
          Padding(
            padding: const EdgeInsets.fromLTRB(16, 8, 16, 8),
            child: Row(
              children: [
                Expanded(
                  child: SingleChildScrollView(
                    scrollDirection: Axis.horizontal,
                    child: Row(
                      children: [
                        _FilterChip(
                          label: 'All',
                          selected: filter == null,
                          onTap: () => ref
                              .read(tailorDesignFilterProvider.notifier)
                              .state = null,
                        ),
                        const SizedBox(width: 8),
                        _FilterChip(
                          label: 'Draft',
                          selected: filter == DesignStatus.draft,
                          onTap: () => ref
                              .read(tailorDesignFilterProvider.notifier)
                              .state = DesignStatus.draft,
                        ),
                        const SizedBox(width: 8),
                        _FilterChip(
                          label: 'Published',
                          selected: filter == DesignStatus.published,
                          onTap: () => ref
                              .read(tailorDesignFilterProvider.notifier)
                              .state = DesignStatus.published,
                        ),
                      ],
                    ),
                  ),
                ),
                const SizedBox(width: 8),
                FilledButton.icon(
                  key: const Key('add_design_button'),
                  onPressed: state.hasProfile ? _openCreateDesign : null,
                  icon: const Icon(Icons.add, size: 18),
                  label: const Text('Add Design'),
                ),
              ],
            ),
          ),
          Expanded(
            child: _buildBody(state, filter),
          ),
        ],
      ),
    );
  }

  Widget _buildBody(TailorCatalogueState state, DesignStatus? filter) {
    if (state.isLoading && state.items.isEmpty) {
      return const RingTLoadingView(message: 'Loading your catalogue…');
    }

    if (state.error != null && state.items.isEmpty) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () =>
            ref.read(tailorCatalogueControllerProvider.notifier).refresh(),
      );
    }

    if (!state.hasProfile) {
      return EmptyStateView(
        icon: Icons.storefront_outlined,
        title: 'Create your business profile first',
        message:
            'Complete your tailor profile in the Atelier tab before adding designs to your catalogue.',
        actionLabel: 'Set Up Business Profile',
        onAction: () => context.push('/tailor/profile'),
      );
    }

    if (state.items.isEmpty) {
      final filterLabel = filter?.displayName.toLowerCase();
      return RefreshIndicator(
        color: AppColors.oxblood,
        onRefresh: () =>
            ref.read(tailorCatalogueControllerProvider.notifier).refresh(),
        child: ListView(
          children: [
            EmptyStateView(
              icon: Icons.collections_outlined,
              title: filterLabel == null
                  ? 'No designs in your catalogue yet'
                  : 'No $filterLabel designs yet',
              message:
                  'Add bespoke garments with photos and pricing. Publish them once they have at least one photo.',
              actionLabel: 'Add Design',
              onAction: _openCreateDesign,
            ),
          ],
        ),
      );
    }

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () =>
          ref.read(tailorCatalogueControllerProvider.notifier).refresh(),
      child: ListView.separated(
        controller: _scrollController,
        padding: const EdgeInsets.fromLTRB(16, 4, 16, 28),
        itemCount: state.items.length + (state.isLoadingMore ? 1 : 0),
        separatorBuilder: (_, __) => const SizedBox(height: 12),
        itemBuilder: (context, index) {
          if (index >= state.items.length) {
            return const Padding(
              padding: EdgeInsets.symmetric(vertical: 16),
              child: Center(child: CircularProgressIndicator()),
            );
          }
          final design = state.items[index];
          return _DesignCatalogueCard(
            design: design,
            onEdit: () => _openEditDesign(design),
            onTogglePublish: () => _togglePublish(design),
            onArchive: () => _archiveDesign(design),
          );
        },
      ),
    );
  }
}

class _FilterChip extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _FilterChip({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return ChoiceChip(
      label: Text(label),
      selected: selected,
      selectedColor: AppColors.oxblood,
      backgroundColor: AppColors.card,
      labelStyle: AppTextStyles.label(
        color: selected ? AppColors.champagne : AppColors.ink,
        fontSize: 13,
      ),
      onSelected: (_) => onTap(),
    );
  }
}

class _DesignCatalogueCard extends StatelessWidget {
  final TailorDesign design;
  final VoidCallback onEdit;
  final VoidCallback onTogglePublish;
  final VoidCallback onArchive;

  const _DesignCatalogueCard({
    required this.design,
    required this.onEdit,
    required this.onTogglePublish,
    required this.onArchive,
  });

  @override
  Widget build(BuildContext context) {
    final priceLabel = CurrencyFormatter.formatNaira(design.priceMinor);
    final ratingLabel = design.averageRating != null
        ? '${design.averageRating!.toStringAsFixed(1)} (${design.ratingCount})'
        : 'No ratings yet';

    return Card(
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: onEdit,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  ClipRRect(
                    borderRadius: BorderRadius.circular(10),
                    child: SizedBox(
                      width: 84,
                      height: 96,
                      child: LazyNetworkImage(
                        url: design.coverPhotoUrl,
                        fit: BoxFit.cover,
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
                            _StatusPill(
                              label: design.status.displayName,
                              background: design.isPublished
                                  ? AppColors.success.withValues(alpha: 0.14)
                                  : AppColors.gold.withValues(alpha: 0.16),
                              foreground: design.isPublished
                                  ? AppColors.success
                                  : AppColors.gold,
                            ),
                            const SizedBox(width: 6),
                            if (!design.isAvailable)
                              _StatusPill(
                                label: 'Unavailable',
                                background:
                                    AppColors.muted.withValues(alpha: 0.14),
                                foreground: AppColors.muted,
                              ),
                          ],
                        ),
                        const SizedBox(height: 6),
                        Text(
                          design.title,
                          style: AppTextStyles.heading(fontSize: 17),
                          maxLines: 2,
                          overflow: TextOverflow.ellipsis,
                        ),
                        const SizedBox(height: 2),
                        Text(
                          '${design.category.displayName} · ${design.turnaroundDays}d turnaround',
                          style: AppTextStyles.body(
                            color: AppColors.muted,
                            fontSize: 12.5,
                          ),
                        ),
                        const SizedBox(height: 6),
                        Text(
                          priceLabel,
                          style: AppTextStyles.label(
                            color: AppColors.oxblood,
                            fontSize: 15,
                            fontWeight: FontWeight.w700,
                          ),
                        ),
                      ],
                    ),
                  ),
                ],
              ),
              const SizedBox(height: 10),
              Row(
                children: [
                  const Icon(
                    Icons.shopping_bag_outlined,
                    size: 15,
                    color: AppColors.muted,
                  ),
                  const SizedBox(width: 4),
                  Text(
                    '${design.completedOrders} completed',
                    style: AppTextStyles.body(
                      color: AppColors.muted,
                      fontSize: 12,
                    ),
                  ),
                  const SizedBox(width: 14),
                  const Icon(
                    Icons.star_outline_rounded,
                    size: 16,
                    color: AppColors.gold,
                  ),
                  const SizedBox(width: 4),
                  Text(
                    ratingLabel,
                    style: AppTextStyles.body(
                      color: AppColors.muted,
                      fontSize: 12,
                    ),
                  ),
                  const Spacer(),
                  Text(
                    '${design.photos.length}/${TailorDesign.maxPhotosPerDesign} photos',
                    style: AppTextStyles.body(
                      color: AppColors.muted,
                      fontSize: 12,
                    ),
                  ),
                ],
              ),
              const Divider(height: 18),
              Wrap(
                spacing: 8,
                runSpacing: 6,
                children: [
                  OutlinedButton.icon(
                    key: Key('edit_design_${design.designId}'),
                    onPressed: onEdit,
                    icon: const Icon(Icons.edit_outlined, size: 16),
                    label: const Text('Edit & Photos'),
                  ),
                  FilledButton.tonalIcon(
                    key: Key('toggle_publish_${design.designId}'),
                    onPressed: onTogglePublish,
                    icon: Icon(
                      design.isPublished
                          ? Icons.visibility_off_outlined
                          : Icons.publish_outlined,
                      size: 16,
                    ),
                    label: Text(design.isPublished ? 'Hide' : 'Publish'),
                  ),
                  TextButton.icon(
                    key: Key('archive_design_${design.designId}'),
                    onPressed: onArchive,
                    style: TextButton.styleFrom(
                      foregroundColor: AppColors.error,
                    ),
                    icon: const Icon(Icons.archive_outlined, size: 16),
                    label: const Text('Archive'),
                  ),
                ],
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _StatusPill extends StatelessWidget {
  final String label;
  final Color background;
  final Color foreground;

  const _StatusPill({
    required this.label,
    required this.background,
    required this.foreground,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 8, vertical: 3),
      decoration: BoxDecoration(
        color: background,
        borderRadius: BorderRadius.circular(999),
      ),
      child: Text(
        label,
        style: AppTextStyles.label(
          color: foreground,
          fontSize: 11,
          fontWeight: FontWeight.w600,
        ),
      ),
    );
  }
}
