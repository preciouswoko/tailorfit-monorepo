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
import '../../../reviews/presentation/widgets/design_reviews_section.dart';
import '../../../wishlist/presentation/widgets/wishlist_heart_button.dart';
import '../state/catalogue_providers.dart';
import '../../domain/entities/catalogue_entities.dart';
import 'design_video_player_page.dart';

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

  void _openOrderCheckout(DesignDetail design) {
    context.push(
      '/customer/orders/new',
      extra: widget.designIdeaId == null
          ? design
          : DesignIdeaOrderArgs(
              design: design,
              designIdeaId: widget.designIdeaId!,
            ),
    );
  }

  void _openFullScreenPhoto(DesignDetail design, int initialIndex) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => _FullScreenDesignPhotoViewer(
          design: design,
          designIdeaId: widget.designIdeaId,
          initialIndex: initialIndex,
          onWatchVideo: design.hasPlayableVideo
              ? () {
                  Navigator.of(context).pop();
                  _openDesignVideo(design);
                }
              : null,
          onOrderNow: () {
            Navigator.of(context).pop();
            _openOrderCheckout(design);
          },
        ),
      ),
    );
  }

  void _openDesignVideo(DesignDetail design) {
    final url = design.videoUrl;
    if (url == null || url.trim().isEmpty) return;
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => DesignVideoPlayerPage(
          title: design.title,
          videoUrl: url,
          design: design,
          designIdeaId: widget.designIdeaId,
          onOrderNow: () {
            Navigator.of(context).pop();
            _openOrderCheckout(design);
          },
        ),
      ),
    );
  }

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
                    Container(
                      height: 430,
                      color: AppColors.ivory,
                      child: Stack(
                        children: [
                          PageView.builder(
                            itemCount: gallery.length,
                            onPageChanged: (i) =>
                                setState(() => _photoIndex = i),
                            itemBuilder: (_, index) => GestureDetector(
                              key: Key('design_hero_photo_$index'),
                              onTap: () => _openFullScreenPhoto(design, index),
                              child: LazyNetworkImage(
                                url: gallery[index],
                                width: double.infinity,
                                height: 430,
                                fit: BoxFit.contain,
                                alignment: Alignment.center,
                              ),
                            ),
                          ),
                          if (design.hasPlayableVideo)
                            Positioned(
                              top: 12,
                              right: 12,
                              child: GestureDetector(
                                key: const Key('design_watch_video_pill'),
                                onTap: () => _openDesignVideo(design),
                                child: Container(
                                  padding: const EdgeInsets.symmetric(
                                    horizontal: 12,
                                    vertical: 7,
                                  ),
                                  decoration: BoxDecoration(
                                    color: AppColors.oxblood,
                                    borderRadius: BorderRadius.circular(20),
                                  ),
                                  child: Row(
                                    mainAxisSize: MainAxisSize.min,
                                    children: [
                                      const Icon(
                                        Icons.play_circle_fill_rounded,
                                        size: 18,
                                        color: AppColors.champagne,
                                      ),
                                      const SizedBox(width: 6),
                                      Text(
                                        'Watch video',
                                        style: AppTextStyles.label(
                                          fontSize: 12,
                                          color: AppColors.ivory,
                                          fontWeight: FontWeight.w600,
                                        ),
                                      ),
                                    ],
                                  ),
                                ),
                              ),
                            ),
                          Positioned(
                            bottom: 12,
                            right: 12,
                            child: GestureDetector(
                              key: const Key('design_zoom_shop_pill'),
                              onTap: () =>
                                  _openFullScreenPhoto(design, _photoIndex),
                              child: Container(
                                padding: const EdgeInsets.symmetric(
                                  horizontal: 10,
                                  vertical: 6,
                                ),
                                decoration: BoxDecoration(
                                  color: AppColors.ink.withValues(alpha: 0.78),
                                  borderRadius: BorderRadius.circular(18),
                                ),
                                child: Row(
                                  mainAxisSize: MainAxisSize.min,
                                  children: [
                                    const Icon(
                                      Icons.zoom_in_rounded,
                                      size: 16,
                                      color: AppColors.champagne,
                                    ),
                                    const SizedBox(width: 5),
                                    Text(
                                      gallery.length > 1
                                          ? 'View full & shop (${_photoIndex + 1}/${gallery.length})'
                                          : 'View full & shop',
                                      style: AppTextStyles.label(
                                        fontSize: 11.5,
                                        color: AppColors.ivory,
                                      ),
                                    ),
                                  ],
                                ),
                              ),
                            ),
                          ),
                          if (gallery.length > 1)
                            Positioned(
                              bottom: 16,
                              left: 14,
                              child: Row(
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
                                            ? AppColors.oxblood
                                            : AppColors.oxblood
                                                .withValues(alpha: 0.3),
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
                          if (design.hasPlayableVideo) ...[
                            const SizedBox(height: 16),
                            Card(
                              key: const Key('design_watch_video_card'),
                              child: ListTile(
                                leading: const CircleAvatar(
                                  backgroundColor: AppColors.oxblood,
                                  child: Icon(
                                    Icons.play_arrow_rounded,
                                    color: AppColors.champagne,
                                  ),
                                ),
                                title: Text(
                                  'Watch showcase video',
                                  style: AppTextStyles.body(
                                    fontWeight: FontWeight.w600,
                                  ),
                                ),
                                subtitle: Text(
                                  'See this design in motion to help you decide.',
                                  style: AppTextStyles.body(
                                    fontSize: 12,
                                    color: AppColors.muted,
                                  ),
                                ),
                                trailing: const Icon(
                                  Icons.play_circle_outline_rounded,
                                  color: AppColors.oxblood,
                                ),
                                onTap: () => _openDesignVideo(design),
                              ),
                            ),
                          ],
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
                          const SizedBox(height: 24),
                          DesignReviewsSection(designId: design.designId),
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
                              ? () => _openOrderCheckout(design)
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

class _FullScreenDesignPhotoViewer extends StatefulWidget {
  final DesignDetail design;
  final String? designIdeaId;
  final int initialIndex;
  final VoidCallback? onWatchVideo;
  final VoidCallback onOrderNow;

  const _FullScreenDesignPhotoViewer({
    required this.design,
    this.designIdeaId,
    required this.initialIndex,
    this.onWatchVideo,
    required this.onOrderNow,
  });

  @override
  State<_FullScreenDesignPhotoViewer> createState() =>
      _FullScreenDesignPhotoViewerState();
}

class _FullScreenDesignPhotoViewerState
    extends State<_FullScreenDesignPhotoViewer> {
  late final PageController _pageController;
  late int _currentIndex;

  @override
  void initState() {
    super.initState();
    _currentIndex = widget.initialIndex;
    _pageController = PageController(initialPage: widget.initialIndex);
  }

  @override
  void dispose() {
    _pageController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final gallery = widget.design.galleryUrls;
    return Scaffold(
      backgroundColor: AppColors.ink,
      appBar: AppBar(
        backgroundColor: AppColors.ink,
        foregroundColor: AppColors.ivory,
        title: Text(
          gallery.length > 1
              ? 'Photo ${_currentIndex + 1} of ${gallery.length}'
              : widget.design.title,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        actions: [
          if (widget.onWatchVideo != null)
            IconButton(
              tooltip: 'Watch video',
              icon: const Icon(
                Icons.play_circle_fill_rounded,
                color: AppColors.champagne,
              ),
              onPressed: widget.onWatchVideo,
            ),
          WishlistHeartButton(designId: widget.design.designId),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            child: PageView.builder(
              controller: _pageController,
              itemCount: gallery.length,
              onPageChanged: (i) => setState(() => _currentIndex = i),
              itemBuilder: (_, index) => InteractiveViewer(
                minScale: 1.0,
                maxScale: 4.0,
                child: Center(
                  child: LazyNetworkImage(
                    url: gallery[index],
                    fit: BoxFit.contain,
                  ),
                ),
              ),
            ),
          ),
          Container(
            padding: const EdgeInsets.fromLTRB(16, 12, 16, 16),
            decoration: const BoxDecoration(
              color: AppColors.card,
              border: Border(top: BorderSide(color: AppColors.border)),
            ),
            child: SafeArea(
              top: false,
              child: Column(
                mainAxisSize: MainAxisSize.min,
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Row(
                    children: [
                      Expanded(
                        child: Text(
                          widget.design.title,
                          maxLines: 1,
                          overflow: TextOverflow.ellipsis,
                          style: AppTextStyles.heading(fontSize: 16),
                        ),
                      ),
                      const SizedBox(width: 8),
                      Text(
                        CurrencyFormatter.formatNaira(widget.design.priceMinor),
                        style: AppTextStyles.heading(
                          fontSize: 16,
                          color: AppColors.gold,
                        ),
                      ),
                    ],
                  ),
                  const SizedBox(height: 10),
                  Row(
                    children: [
                      if (widget.design.isAvailable) ...[
                        Expanded(
                          child: AddToCartButton(
                            design: widget.design,
                            designIdeaId: widget.designIdeaId,
                          ),
                        ),
                        const SizedBox(width: 10),
                      ],
                      Expanded(
                        child: TailorFitPrimaryButton(
                          key: const Key('fullscreen_order_now_button'),
                          label: widget.design.isAvailable
                              ? 'Order now'
                              : 'Currently unavailable',
                          onPressed: widget.design.isAvailable
                              ? widget.onOrderNow
                              : null,
                        ),
                      ),
                    ],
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
