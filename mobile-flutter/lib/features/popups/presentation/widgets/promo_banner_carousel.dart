import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/app_popup.dart';
import '../state/popup_providers.dart';
import 'popup_modal_host.dart';

class _FallbackPromoSlide {
  final String eyebrow;
  final String title;
  final String subtitle;
  final String ctaLabel;
  final String? route;
  final IconData icon;

  const _FallbackPromoSlide({
    required this.eyebrow,
    required this.title,
    required this.subtitle,
    required this.ctaLabel,
    this.route,
    required this.icon,
  });
}

/// Chowdeck-style horizontal auto-scrolling promo banner carousel shown on
/// Customer, Tailor, and Rider home screens. Displays active graphic campaigns
/// uploaded in Admin → Content & Popups for the user's role (`All`, `Customer`,
/// `Tailor`, or `Rider`), with crisp branded fallback slides when none are live.
class PromoBannerCarousel extends ConsumerStatefulWidget {
  final String role;
  final EdgeInsetsGeometry padding;

  const PromoBannerCarousel({
    super.key,
    required this.role,
    this.padding = const EdgeInsets.fromLTRB(16, 12, 16, 8),
  });

  @override
  ConsumerState<PromoBannerCarousel> createState() =>
      _PromoBannerCarouselState();
}

class _PromoBannerCarouselState extends ConsumerState<PromoBannerCarousel> {
  final PageController _pageController = PageController(viewportFraction: 0.94);
  Timer? _autoTimer;
  int _currentIndex = 0;

  List<_FallbackPromoSlide> _fallbacksForRole() {
    switch (widget.role.toLowerCase()) {
      case 'tailor':
        return const [
          _FallbackPromoSlide(
            eyebrow: 'TAILOR STUDIO',
            title: 'Win custom requests nearby',
            subtitle: 'Send quotes with your price & turnaround time.',
            ctaLabel: 'Open requests',
            route: '/tailor/custom-requests',
            icon: Icons.design_services_rounded,
          ),
          _FallbackPromoSlide(
            eyebrow: 'GROW YOUR ATELIER',
            title: 'Publish your best styles',
            subtitle: 'Verified tailors appear at the top of Customer Market.',
            ctaLabel: 'Upload design',
            route: '/tailor/designs/new',
            icon: Icons.auto_awesome_rounded,
          ),
        ];
      case 'rider':
        return const [
          _FallbackPromoSlide(
            eyebrow: 'TAILORFIT DISPATCH',
            title: 'Stay online for nearby pickups',
            subtitle: 'Instant fabric & garment deliveries across your zone.',
            ctaLabel: 'Support',
            route: '/support',
            icon: Icons.delivery_dining_rounded,
          ),
          _FallbackPromoSlide(
            eyebrow: 'SAFE HANDOVER',
            title: 'Always confirm 4-digit codes',
            subtitle: 'Every verified handover protects your earnings.',
            ctaLabel: 'Support',
            route: '/support',
            icon: Icons.verified_user_rounded,
          ),
        ];
      default:
        return const [
          _FallbackPromoSlide(
            eyebrow: 'BESPOKE TAILORING',
            title: 'Turn your fabric into style',
            subtitle: 'Snap your fabric & get tailored ideas or quotes fast.',
            ctaLabel: 'Try now',
            route: '/customer/design-ideas',
            icon: Icons.auto_awesome_rounded,
          ),
          _FallbackPromoSlide(
            eyebrow: 'CUSTOM REQUESTS',
            title: 'Drop a design, pick your tailor',
            subtitle: 'Compare quotes, ratings & turnaround times easily.',
            ctaLabel: 'Drop design',
            route: '/customer/custom-requests/new',
            icon: Icons.add_photo_alternate_rounded,
          ),
        ];
    }
  }

  void _configureAutoScroll(int count) {
    _autoTimer?.cancel();
    if (count <= 1) return;
    _autoTimer = Timer.periodic(const Duration(seconds: 5), (_) {
      if (!mounted || !_pageController.hasClients) return;
      final next = (_currentIndex + 1) % count;
      _pageController.animateToPage(
        next,
        duration: const Duration(milliseconds: 380),
        curve: Curves.easeOutCubic,
      );
    });
  }

  @override
  void dispose() {
    _autoTimer?.cancel();
    _pageController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final banners = ref.watch(promoBannersProvider).valueOrNull ?? const [];
    final fallbacks = _fallbacksForRole();
    final itemCount = banners.isNotEmpty ? banners.length : fallbacks.length;

    if (itemCount == 0) return const SizedBox.shrink();

    // Keep auto-scroll timer aligned with current banner count.
    if (_autoTimer == null && itemCount > 1) {
      WidgetsBinding.instance.addPostFrameCallback((_) {
        if (mounted) _configureAutoScroll(itemCount);
      });
    }

    return Padding(
      padding: widget.padding,
      child: Column(
        key: const Key('promo_banner_carousel'),
        mainAxisSize: MainAxisSize.min,
        children: [
          SizedBox(
            height: 136,
            child: PageView.builder(
              controller: _pageController,
              itemCount: itemCount,
              onPageChanged: (idx) => setState(() => _currentIndex = idx),
              itemBuilder: (context, index) {
                if (banners.isNotEmpty) {
                  return Padding(
                    padding: const EdgeInsets.symmetric(horizontal: 4),
                    child: _AdminPromoCard(popup: banners[index]),
                  );
                }
                return Padding(
                  padding: const EdgeInsets.symmetric(horizontal: 4),
                  child: _BrandedPromoCard(slide: fallbacks[index]),
                );
              },
            ),
          ),
          if (itemCount > 1) ...[
            const SizedBox(height: 8),
            Row(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                for (var i = 0; i < itemCount; i++)
                  AnimatedContainer(
                    duration: const Duration(milliseconds: 220),
                    margin: const EdgeInsets.symmetric(horizontal: 3),
                    width: i == _currentIndex ? 18 : 6,
                    height: 6,
                    decoration: BoxDecoration(
                      color: i == _currentIndex
                          ? AppColors.gold
                          : AppColors.muted.withValues(alpha: 0.35),
                      borderRadius: BorderRadius.circular(99),
                    ),
                  ),
              ],
            ),
          ],
        ],
      ),
    );
  }
}

class _AdminPromoCard extends StatelessWidget {
  final AppPopup popup;

  const _AdminPromoCard({required this.popup});

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      key: Key('promo_banner_${popup.popupId}'),
      onTap: () {
        if (popup.hasCta) {
          context.push(popup.ctaRoute!.trim());
        } else {
          showDialog<void>(
            context: context,
            builder: (_) => PopupCampaignDialog(popup: popup),
          );
        }
      },
      child: ClipRRect(
        borderRadius: BorderRadius.circular(18),
        child: Stack(
          fit: StackFit.expand,
          children: [
            if (popup.imageUrl != null && popup.imageUrl!.trim().isNotEmpty)
              LazyNetworkImage(
                url: popup.imageUrl,
                borderRadius: BorderRadius.circular(18),
              )
            else
              Container(color: AppColors.oxblood),
            Container(
              decoration: BoxDecoration(
                gradient: LinearGradient(
                  begin: Alignment.centerLeft,
                  end: Alignment.centerRight,
                  colors: [
                    AppColors.oxbloodDeep.withValues(alpha: 0.86),
                    AppColors.oxbloodDeep.withValues(alpha: 0.2),
                  ],
                ),
              ),
            ),
            Padding(
              padding: const EdgeInsets.all(16),
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  if (popup.title != null && popup.title!.trim().isNotEmpty)
                    Text(
                      popup.title!,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.heading(
                        fontSize: 17,
                        color: AppColors.ivory,
                      ),
                    ),
                  if (popup.body != null && popup.body!.trim().isNotEmpty) ...[
                    const SizedBox(height: 4),
                    Text(
                      popup.body!,
                      maxLines: 2,
                      overflow: TextOverflow.ellipsis,
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: AppColors.champagne,
                      ),
                    ),
                  ],
                  if (popup.hasCta) ...[
                    const SizedBox(height: 8),
                    Container(
                      padding: const EdgeInsets.symmetric(
                        horizontal: 10,
                        vertical: 4,
                      ),
                      decoration: BoxDecoration(
                        color: AppColors.champagne,
                        borderRadius: BorderRadius.circular(99),
                      ),
                      child: Text(
                        popup.ctaLabel!,
                        style: AppTextStyles.label(
                          fontSize: 11.5,
                          color: AppColors.oxbloodDeep,
                          fontWeight: FontWeight.w700,
                        ),
                      ),
                    ),
                  ],
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class _BrandedPromoCard extends StatelessWidget {
  final _FallbackPromoSlide slide;

  const _BrandedPromoCard({required this.slide});

  @override
  Widget build(BuildContext context) {
    return GestureDetector(
      onTap: slide.route != null ? () => context.push(slide.route!) : null,
      child: Container(
        decoration: BoxDecoration(
          borderRadius: BorderRadius.circular(18),
          gradient: const LinearGradient(
            begin: Alignment.topLeft,
            end: Alignment.bottomRight,
            colors: [AppColors.oxblood, AppColors.oxbloodDeep],
          ),
        ),
        padding: const EdgeInsets.all(16),
        child: Row(
          children: [
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                mainAxisAlignment: MainAxisAlignment.center,
                children: [
                  Text(
                    slide.eyebrow,
                    style: AppTextStyles.label(
                      fontSize: 10,
                      color: AppColors.champagne,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                  const SizedBox(height: 4),
                  Text(
                    slide.title,
                    maxLines: 1,
                    overflow: TextOverflow.ellipsis,
                    style: AppTextStyles.heading(
                      fontSize: 17,
                      color: AppColors.ivory,
                    ),
                  ),
                  const SizedBox(height: 3),
                  Text(
                    slide.subtitle,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: AppTextStyles.body(
                      fontSize: 12,
                      color: AppColors.ivory.withValues(alpha: 0.85),
                    ),
                  ),
                ],
              ),
            ),
            const SizedBox(width: 12),
            Column(
              mainAxisAlignment: MainAxisAlignment.center,
              children: [
                Container(
                  width: 48,
                  height: 48,
                  decoration: BoxDecoration(
                    color: AppColors.champagne.withValues(alpha: 0.16),
                    borderRadius: BorderRadius.circular(14),
                    border: Border.all(
                      color: AppColors.champagne.withValues(alpha: 0.4),
                    ),
                  ),
                  child: Icon(
                    slide.icon,
                    color: AppColors.champagne,
                    size: 26,
                  ),
                ),
                const SizedBox(height: 8),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                  decoration: BoxDecoration(
                    color: AppColors.champagne,
                    borderRadius: BorderRadius.circular(99),
                  ),
                  child: Text(
                    slide.ctaLabel,
                    style: AppTextStyles.label(
                      fontSize: 11,
                      color: AppColors.oxbloodDeep,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
