import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/fingerprint_reminder_card.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../popups/presentation/widgets/promo_banner_carousel.dart';
import '../../../premium/presentation/state/premium_providers.dart';
import '../../../premium/presentation/widgets/premium_home_widgets.dart';
import '../../domain/entities/catalogue_entities.dart';
import '../state/catalogue_providers.dart';
import '../widgets/customer_feature_icon_grid.dart';
import '../widgets/design_card.dart';

class CustomerHomePage extends ConsumerStatefulWidget {
  final VoidCallback? onOpenMarket;

  /// Opens the market with the cursor already in its search box.
  final VoidCallback? onSearch;

  const CustomerHomePage({super.key, this.onOpenMarket, this.onSearch});

  @override
  ConsumerState<CustomerHomePage> createState() => _CustomerHomePageState();
}

class _CustomerHomePageState extends ConsumerState<CustomerHomePage> {
  DesignCategory? _selectedCategory;

  @override
  Widget build(BuildContext context) {
    final bestSellersAsync = ref.watch(bestSellersProvider(_selectedCategory));
    final tailorsAsync = ref.watch(featuredTailorsProvider);
    final premiumSub = ref.watch(premiumStatusProvider).valueOrNull;

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () async {
        ref.invalidate(bestSellersProvider(_selectedCategory));
        ref.invalidate(featuredTailorsProvider);
        await Future.wait([
          ref.read(bestSellersProvider(_selectedCategory).future),
          ref.read(featuredTailorsProvider.future),
          ref.read(premiumStatusProvider.notifier).refresh(silent: true),
        ]);
      },
      child: CustomScrollView(
        slivers: [
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(20, 14, 20, 4),
              child: _HeroBanner(
                isPremium: premiumSub?.isPremium == true,
                onPremiumTap: () => context.push('/customer/premium'),
                onSearchTap: widget.onSearch ?? widget.onOpenMarket,
              ),
            ),
          ),
          const SliverToBoxAdapter(
            child: PromoBannerCarousel(
              role: 'Customer',
              padding: EdgeInsets.fromLTRB(16, 8, 16, 4),
            ),
          ),
          const SliverToBoxAdapter(
            child: CustomerFeatureIconGrid(
              padding: EdgeInsets.fromLTRB(16, 6, 16, 10),
            ),
          ),
          const SliverToBoxAdapter(
            child: FingerprintReminderCard(
              padding: EdgeInsets.fromLTRB(16, 0, 16, 12),
            ),
          ),
          if (premiumSub != null &&
              !premiumSub.isPremium &&
              premiumSub.available)
            SliverToBoxAdapter(
              child: Padding(
                padding: const EdgeInsets.fromLTRB(20, 0, 20, 12),
                child: PremiumUpgradeCard(
                  subscription: premiumSub,
                  onUpgrade: () => context.push('/customer/premium'),
                ),
              ),
            ),
          SliverToBoxAdapter(
            child: SizedBox(
              height: 48,
              child: ListView(
                scrollDirection: Axis.horizontal,
                padding: const EdgeInsets.symmetric(horizontal: 16),
                children: [
                  _CategoryPill(
                    label: 'All',
                    selected: _selectedCategory == null,
                    onTap: () => setState(() => _selectedCategory = null),
                  ),
                  for (final cat in DesignCategory.values)
                    _CategoryPill(
                      label: cat.displayName,
                      selected: _selectedCategory == cat,
                      onTap: () => setState(() => _selectedCategory = cat),
                    ),
                ],
              ),
            ),
          ),
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(20, 20, 20, 10),
              child: Row(
                children: [
                  Expanded(
                    child: Text(
                      'Best Sellers',
                      style: AppTextStyles.heading(fontSize: 22),
                    ),
                  ),
                  if (widget.onOpenMarket != null)
                    TextButton(
                      onPressed: widget.onOpenMarket,
                      child: Text(
                        'Explore Market',
                        style: AppTextStyles.label(
                          color: AppColors.gold,
                          fontWeight: FontWeight.w600,
                        ),
                      ),
                    ),
                ],
              ),
            ),
          ),
          bestSellersAsync.when(
            loading: () => const SliverToBoxAdapter(
              child: Padding(
                padding: EdgeInsets.symmetric(vertical: 40),
                child: RingTLoadingView(message: 'Loading best sellers...'),
              ),
            ),
            error: (err, _) => SliverToBoxAdapter(
              child: ErrorStateView(
                error: err,
                onRetry: () =>
                    ref.invalidate(bestSellersProvider(_selectedCategory)),
              ),
            ),
            data: (page) {
              if (page.items.isEmpty) {
                return SliverToBoxAdapter(
                  child: EmptyStateView(
                    icon: Icons.checkroom_outlined,
                    title: 'No best sellers yet',
                    message: _selectedCategory == null
                        ? 'Published designs from verified tailors will appear here.'
                        : 'No ${_selectedCategory!.displayName} designs are available yet.',
                    actionLabel: _selectedCategory != null ? 'Show All' : null,
                    onAction: _selectedCategory != null
                        ? () => setState(() => _selectedCategory = null)
                        : null,
                  ),
                );
              }
              return SliverPadding(
                padding: const EdgeInsets.symmetric(horizontal: 16),
                sliver: SliverGrid(
                  delegate: SliverChildBuilderDelegate(
                    (context, index) {
                      final design = page.items[index];
                      return DesignCard(
                        design: design,
                        onTap: () => context
                            .push('/customer/designs/${design.designId}'),
                      );
                    },
                    childCount: page.items.length,
                  ),
                  gridDelegate: const SliverGridDelegateWithFixedCrossAxisCount(
                    crossAxisCount: 2,
                    mainAxisSpacing: 12,
                    crossAxisSpacing: 12,
                    childAspectRatio: 0.72,
                  ),
                ),
              );
            },
          ),
          SliverToBoxAdapter(
            child: Padding(
              padding: const EdgeInsets.fromLTRB(20, 24, 20, 10),
              child: Text(
                'Verified Tailors',
                style: AppTextStyles.heading(fontSize: 22),
              ),
            ),
          ),
          tailorsAsync.when(
            loading: () => const SliverToBoxAdapter(
              child: Padding(
                padding: EdgeInsets.symmetric(vertical: 28),
                child: RingTLoadingView(message: 'Loading verified tailors...'),
              ),
            ),
            error: (err, _) => SliverToBoxAdapter(
              child: ErrorStateView(
                error: err,
                onRetry: () => ref.invalidate(featuredTailorsProvider),
              ),
            ),
            data: (page) {
              if (page.items.isEmpty) {
                return const SliverToBoxAdapter(
                  child: EmptyStateView(
                    icon: Icons.storefront_outlined,
                    title: 'No verified tailors yet',
                    message: 'Verified tailors in your area will appear here.',
                  ),
                );
              }
              return SliverToBoxAdapter(
                child: SizedBox(
                  height: 204,
                  child: ListView.separated(
                    scrollDirection: Axis.horizontal,
                    padding: const EdgeInsets.fromLTRB(16, 0, 16, 20),
                    itemCount: page.items.length,
                    separatorBuilder: (_, __) => const SizedBox(width: 12),
                    itemBuilder: (context, index) {
                      final tailor = page.items[index];
                      return _TailorCard(
                        tailor: tailor,
                        onTap: () => context
                            .push('/customer/tailors/${tailor.tailorId}'),
                      );
                    },
                  ),
                ),
              );
            },
          ),
          const SliverToBoxAdapter(child: SizedBox(height: 16)),
        ],
      ),
    );
  }
}

class _HeroBanner extends StatelessWidget {
  final bool isPremium;
  final VoidCallback? onPremiumTap;
  final VoidCallback? onSearchTap;

  const _HeroBanner({
    this.isPremium = false,
    this.onPremiumTap,
    this.onSearchTap,
  });

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.all(20),
      decoration: BoxDecoration(
        color: AppColors.oxblood,
        borderRadius: BorderRadius.circular(18),
      ),
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Row(
            children: [
              Expanded(
                child: Text(
                  'BESPOKE TAILORING',
                  style: AppTextStyles.label(
                    fontSize: 11,
                    color: AppColors.champagne,
                    fontWeight: FontWeight.w700,
                  ),
                ),
              ),
              if (isPremium) PremiumGreetingBadge(onTap: onPremiumTap),
            ],
          ),
          const SizedBox(height: 6),
          Text(
            'Crafted to your exact fit',
            style: AppTextStyles.heading(
              fontSize: 24,
              color: AppColors.ivory,
            ),
          ),
          const SizedBox(height: 14),
          InkWell(
            onTap: onSearchTap,
            borderRadius: BorderRadius.circular(12),
            child: Container(
              padding: const EdgeInsets.symmetric(horizontal: 14, vertical: 12),
              decoration: BoxDecoration(
                color: AppColors.ivory,
                borderRadius: BorderRadius.circular(12),
              ),
              child: Row(
                children: [
                  const Icon(Icons.search, color: AppColors.muted, size: 20),
                  const SizedBox(width: 10),
                  Text(
                    'Search Agbada, Kaftan, tailors...',
                    style: AppTextStyles.body(
                      fontSize: 14,
                      color: AppColors.muted,
                    ),
                  ),
                ],
              ),
            ),
          ),
        ],
      ),
    );
  }
}

class _CategoryPill extends StatelessWidget {
  final String label;
  final bool selected;
  final VoidCallback onTap;

  const _CategoryPill({
    required this.label,
    required this.selected,
    required this.onTap,
  });

  @override
  Widget build(BuildContext context) {
    return Padding(
      padding: const EdgeInsets.only(right: 8),
      child: ChoiceChip(
        label: Text(label),
        selected: selected,
        onSelected: (_) => onTap(),
        selectedColor: AppColors.oxblood,
        backgroundColor: AppColors.card,
        side: const BorderSide(color: AppColors.border),
        materialTapTargetSize: MaterialTapTargetSize.shrinkWrap,
        visualDensity: VisualDensity.compact,
        labelStyle: AppTextStyles.label(
          color: selected ? AppColors.champagne : AppColors.ink,
          fontWeight: selected ? FontWeight.w600 : FontWeight.w500,
        ),
      ),
    );
  }
}

class _TailorCard extends StatelessWidget {
  final TailorSummary tailor;
  final VoidCallback onTap;

  const _TailorCard({required this.tailor, required this.onTap});

  @override
  Widget build(BuildContext context) {
    return SizedBox(
      width: 210,
      child: Card(
        clipBehavior: Clip.antiAlias,
        child: InkWell(
          onTap: onTap,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              LazyNetworkImage(
                url: tailor.coverPhotoUrl,
                height: 82,
                width: double.infinity,
                placeholderIcon: Icons.storefront_outlined,
              ),
              Padding(
                padding: const EdgeInsets.all(10),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Text(
                            tailor.businessName,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: AppTextStyles.body(
                              fontSize: 14,
                              fontWeight: FontWeight.w600,
                            ),
                          ),
                        ),
                        const Icon(
                          Icons.verified,
                          size: 15,
                          color: AppColors.gold,
                        ),
                      ],
                    ),
                    const SizedBox(height: 2),
                    Text(
                      tailor.locationLabel,
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.body(
                        fontSize: 11,
                        color: AppColors.muted,
                      ),
                    ),
                    const SizedBox(height: 4),
                    Text(
                      '${tailor.priceBand.displayLabel} • ${tailor.leadTimeDays}d lead time',
                      maxLines: 1,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.label(
                        fontSize: 11,
                        color: AppColors.oxblood,
                        fontWeight: FontWeight.w600,
                      ),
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
