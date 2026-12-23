import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../cart/presentation/widgets/add_to_cart_button.dart';
import '../../../cart/presentation/widgets/cart_icon_button.dart';
import '../../../wishlist/presentation/widgets/wishlist_heart_button.dart';
import '../state/catalogue_providers.dart';
import '../../domain/entities/catalogue_entities.dart';

class ProductDetailPage extends ConsumerStatefulWidget {
  final String designId;

  /// Set when the customer chose this design in their fabric design ideas
  /// (T38); the order then keeps that choice as its design spec.
  final String? designIdeaId;

  const ProductDetailPage({
    super.key,
    required this.designId,
    this.designIdeaId,
  });

  @override
  ConsumerState<ProductDetailPage> createState() => _ProductDetailPageState();
}

class _ProductDetailPageState extends ConsumerState<ProductDetailPage> {
  int _photoIndex = 0;

  @override
  Widget build(BuildContext context) {
    final detailAsync = ref.watch(designDetailProvider(widget.designId));

    return Scaffold(
      appBar: AppBar(
        title: const Text('Design Details'),
        actions: [
          WishlistHeartButton(designId: widget.designId),
          const CartIconButton(),
        ],
      ),
      body: detailAsync.when(
        loading: () => const RingTLoadingView(message: 'Loading design...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(designDetailProvider(widget.designId)),
        ),
        data: (design) {
          final gallery = design.galleryUrls;
          return Column(
            children: [
              Expanded(
                child: ListView(
                  children: [
                    SizedBox(
                      height: 300,
                      child: Stack(
                        children: [
                          PageView.builder(
                            itemCount: gallery.length,
                            onPageChanged: (i) =>
                                setState(() => _photoIndex = i),
                            itemBuilder: (_, index) => LazyNetworkImage(
                              url: gallery[index],
                              width: double.infinity,
                              height: 300,
                            ),
                          ),
                          if (gallery.length > 1)
                            Positioned(
                              bottom: 12,
                              left: 0,
                              right: 0,
                              child: Row(
                                mainAxisAlignment: MainAxisAlignment.center,
                                children: [
                                  for (var i = 0; i < gallery.length; i++)
                                    Container(
                                      width: _photoIndex == i ? 20 : 8,
                                      height: 8,
                                      margin: const EdgeInsets.symmetric(
                                        horizontal: 3,
                                      ),
                                      decoration: BoxDecoration(
                                        color: _photoIndex == i
                                            ? AppColors.champagne
                                            : AppColors.ivory.withValues(alpha: 0.65),
                                        borderRadius: BorderRadius.circular(4),
                                      ),
                                    ),
                                ],
                              ),
                            ),
                        ],
                      ),
                    ),
                    Padding(
                      padding: const EdgeInsets.all(20),
                      child: Column(
                        crossAxisAlignment: CrossAxisAlignment.start,
                        children: [
                          Row(
                            children: [
                              Container(
                                padding: const EdgeInsets.symmetric(
                                  horizontal: 10,
                                  vertical: 4,
                                ),
                                decoration: BoxDecoration(
                                  color: AppColors.oxblood,
                                  borderRadius: BorderRadius.circular(12),
                                ),
                                child: Text(
                                  design.category.displayName,
                                  style: AppTextStyles.label(
                                    fontSize: 11,
                                    color: AppColors.champagne,
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                              ),
                              const SizedBox(width: 8),
                              if (!design.isAvailable)
                                Container(
                                  padding: const EdgeInsets.symmetric(
                                    horizontal: 10,
                                    vertical: 4,
                                  ),
                                  decoration: BoxDecoration(
                                    color: AppColors.errorSurface,
                                    borderRadius: BorderRadius.circular(12),
                                  ),
                                  child: Text(
                                    'Unavailable',
                                    style: AppTextStyles.label(
                                      fontSize: 11,
                                      color: AppColors.error,
                                      fontWeight: FontWeight.w600,
                                    ),
                                  ),
                                ),
                            ],
                          ),
                          const SizedBox(height: 12),
                          Text(
                            design.title,
                            style: AppTextStyles.heading(fontSize: 26),
                          ),
                          const SizedBox(height: 6),
                          Text(
                            CurrencyFormatter.formatNaira(design.priceMinor),
                            style: AppTextStyles.heading(
                              fontSize: 22,
                              color: AppColors.gold,
                            ),
                          ),
                          const SizedBox(height: 12),
                          Wrap(
                            spacing: 16,
                            runSpacing: 8,
                            children: [
                              _MetaItem(
                                icon: Icons.schedule_outlined,
                                label:
                                    '${design.turnaroundDays} days turnaround',
                              ),
                              _MetaItem(
                                icon: Icons.shopping_bag_outlined,
                                label: '${design.completedOrders} completed',
                              ),
                              if (design.averageRating != null)
                                _MetaItem(
                                  icon: Icons.star_rounded,
                                  label:
                                      '${design.averageRating!.toStringAsFixed(1)} (${design.ratingCount})',
                                  iconColor: AppColors.gold,
                                ),
                            ],
                          ),
                          const SizedBox(height: 20),
                          Card(
                            child: ListTile(
                              leading: const CircleAvatar(
                                backgroundColor: AppColors.oxblood,
                                child: Icon(
                                  Icons.storefront_outlined,
                                  color: AppColors.champagne,
                                  size: 20,
                                ),
                              ),
                              title: Row(
                                children: [
                                  Expanded(
                                    child: Text(
                                      design.tailorBusinessName,
                                      style: AppTextStyles.body(
                                        fontWeight: FontWeight.w600,
                                      ),
                                    ),
                                  ),
                                  const Icon(
                                    Icons.verified,
                                    size: 16,
                                    color: AppColors.gold,
                                  ),
                                ],
                              ),
                              subtitle: Text(
                                '${design.tailorCity}, ${design.tailorCountryCode}',
                                style: AppTextStyles.body(
                                  fontSize: 12,
                                  color: AppColors.muted,
                                ),
                              ),
                              trailing: const Icon(Icons.chevron_right),
                              onTap: () => context
                                  .push('/customer/tailors/${design.tailorId}'),
                            ),
                          ),
                          if (design.description != null &&
                              design.description!.trim().isNotEmpty) ...[
                            const SizedBox(height: 20),
                            Text(
                              'About this design',
                              style: AppTextStyles.heading(fontSize: 18),
                            ),
                            const SizedBox(height: 8),
                            Text(
                              design.description!.trim(),
                              style: AppTextStyles.body(
                                fontSize: 14,
                                color: AppColors.ink,
                              ),
                            ),
                          ],
                        ],
                      ),
                    ),
                  ],
                ),
              ),
              Container(
                padding: const EdgeInsets.fromLTRB(20, 12, 20, 20),
                decoration: const BoxDecoration(
                  color: AppColors.card,
                  border: Border(top: BorderSide(color: AppColors.border)),
                ),
                child: SafeArea(
                  top: false,
                  child: Row(
                    children: [
                      if (design.isAvailable) ...[
                        Expanded(
                          child: AddToCartButton(
                            design: design,
                            designIdeaId: widget.designIdeaId,
                          ),
                        ),
                        const SizedBox(width: 12),
                      ],
                      Expanded(
                        child: TailorFitPrimaryButton(
                          label: design.isAvailable
                              ? 'Order now'
                              : 'Currently unavailable',
                          onPressed: design.isAvailable
                              ? () => context.push(
                                    '/customer/orders/new',
                                    extra: widget.designIdeaId == null
                                        ? design
                                        : DesignIdeaOrderArgs(
                                            design: design,
                                            designIdeaId: widget.designIdeaId!,
                                          ),
                                  )
                              : null,
                        ),
                      ),
                    ],
                  ),
                ),
              ),
            ],
          );
        },
      ),
    );
  }
}

class _MetaItem extends StatelessWidget {
  final IconData icon;
  final String label;
  final Color iconColor;

  const _MetaItem({
    required this.icon,
    required this.label,
    this.iconColor = AppColors.oxblood,
  });

  @override
  Widget build(BuildContext context) {
    return Row(
      mainAxisSize: MainAxisSize.min,
      children: [
        Icon(icon, size: 16, color: iconColor),
        const SizedBox(width: 4),
        Text(
          label,
          style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
        ),
      ],
    );
  }
}
