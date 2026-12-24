import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../../domain/entities/review_entities.dart';
import '../state/review_providers.dart';

/// Displays verified customer reviews on a Design Details screen, including star
/// ratings, garment condition badges, comments, and zoomable delivered-item photos.
class DesignReviewsSection extends ConsumerWidget {
  final String designId;

  const DesignReviewsSection({super.key, required this.designId});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(authControllerProvider).session;
    if (session == null) return const SizedBox.shrink();

    final reviewsAsync = ref.watch(designReviewsProvider(designId));
    return reviewsAsync.when(
      loading: () => const Padding(
        padding: EdgeInsets.symmetric(vertical: 12),
        child: LinearProgressIndicator(color: AppColors.oxblood),
      ),
      error: (_, __) => const SizedBox.shrink(),
      data: (page) {
        return Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    'Customer reviews',
                    style: AppTextStyles.heading(fontSize: 18),
                  ),
                ),
                if (page.averageRating != null)
                  Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      const Icon(
                        Icons.star_rounded,
                        size: 18,
                        color: AppColors.gold,
                      ),
                      const SizedBox(width: 4),
                      Text(
                        '${page.averageRating!.toStringAsFixed(1)} (${page.reviewCount})',
                        style: AppTextStyles.label(
                          fontSize: 13.5,
                          color: AppColors.oxblood,
                        ),
                      ),
                    ],
                  ),
              ],
            ),
            const SizedBox(height: 8),
            if (page.items.isEmpty)
              Container(
                width: double.infinity,
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(
                  color: AppColors.card,
                  borderRadius: BorderRadius.circular(14),
                  border: Border.all(color: AppColors.border),
                ),
                child: Text(
                  'No verified buyer reviews yet. After your order is delivered, you can rate it, share its condition, and upload photos of what you received.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
              )
            else
              for (final review in page.items) ...[
                _ReviewCard(review: review),
                const SizedBox(height: 10),
              ],
          ],
        );
      },
    );
  }
}

class _ReviewCard extends StatelessWidget {
  final DesignReview review;

  const _ReviewCard({required this.review});

  Color _conditionBg(ReviewCondition c) => switch (c) {
        ReviewCondition.excellent => AppColors.success.withValues(alpha: 0.12),
        ReviewCondition.good => AppColors.champagne.withValues(alpha: 0.3),
        ReviewCondition.fair => AppColors.gold.withValues(alpha: 0.2),
        ReviewCondition.poor => AppColors.errorSurface,
      };

  Color _conditionFg(ReviewCondition c) => switch (c) {
        ReviewCondition.excellent => AppColors.success,
        ReviewCondition.good => AppColors.oxblood,
        ReviewCondition.fair => AppColors.oxblood,
        ReviewCondition.poor => AppColors.error,
      };

  void _openPhotoZoom(BuildContext context, List<String> urls, int initial) {
    Navigator.of(context).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => _ReviewPhotoLightbox(urls: urls, initialIndex: initial),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    final photoUrls = review.photos
        .map((p) => p.url)
        .whereType<String>()
        .where((u) => u.isNotEmpty)
        .toList();

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    review.customerName,
                    style: AppTextStyles.label(fontSize: 14),
                  ),
                ),
                Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    for (var i = 1; i <= 5; i++)
                      Icon(
                        i <= review.rating
                            ? Icons.star_rounded
                            : Icons.star_outline_rounded,
                        size: 16,
                        color: AppColors.gold,
                      ),
                  ],
                ),
              ],
            ),
            const SizedBox(height: 6),
            Wrap(
              spacing: 8,
              runSpacing: 6,
              crossAxisAlignment: WrapCrossAlignment.center,
              children: [
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 8,
                    vertical: 3,
                  ),
                  decoration: BoxDecoration(
                    color: _conditionBg(review.condition),
                    borderRadius: BorderRadius.circular(10),
                  ),
                  child: Text(
                    review.condition.shortLabel,
                    style: AppTextStyles.label(
                      fontSize: 11.5,
                      color: _conditionFg(review.condition),
                    ),
                  ),
                ),
                Text(
                  'Verified order · ${_formatShortDate(review.createdAtUtc.toLocal())}',
                  style: AppTextStyles.body(
                    fontSize: 11.5,
                    color: AppColors.muted,
                  ),
                ),
              ],
            ),
            if (review.comment != null && review.comment!.trim().isNotEmpty) ...[
              const SizedBox(height: 8),
              Text(
                review.comment!.trim(),
                style: AppTextStyles.body(fontSize: 13.5, color: AppColors.ink),
              ),
            ],
            if (photoUrls.isNotEmpty) ...[
              const SizedBox(height: 10),
              SizedBox(
                height: 82,
                child: ListView.separated(
                  scrollDirection: Axis.horizontal,
                  itemCount: photoUrls.length,
                  separatorBuilder: (_, __) => const SizedBox(width: 8),
                  itemBuilder: (ctx, i) => GestureDetector(
                    onTap: () => _openPhotoZoom(ctx, photoUrls, i),
                    child: LazyNetworkImage(
                      url: photoUrls[i],
                      width: 82,
                      height: 82,
                      borderRadius: BorderRadius.circular(10),
                    ),
                  ),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _ReviewPhotoLightbox extends StatefulWidget {
  final List<String> urls;
  final int initialIndex;

  const _ReviewPhotoLightbox({
    required this.urls,
    required this.initialIndex,
  });

  @override
  State<_ReviewPhotoLightbox> createState() => _ReviewPhotoLightboxState();
}

class _ReviewPhotoLightboxState extends State<_ReviewPhotoLightbox> {
  late final PageController _pages =
      PageController(initialPage: widget.initialIndex);

  @override
  void dispose() {
    _pages.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppColors.ink,
      appBar: AppBar(
        backgroundColor: AppColors.ink,
        foregroundColor: AppColors.ivory,
        title: const Text('Customer photo'),
      ),
      body: PageView.builder(
        controller: _pages,
        itemCount: widget.urls.length,
        itemBuilder: (_, index) => InteractiveViewer(
          minScale: 1.0,
          maxScale: 4.0,
          child: Center(
            child: LazyNetworkImage(
              url: widget.urls[index],
              fit: BoxFit.contain,
            ),
          ),
        ),
      ),
    );
  }
}

String _formatShortDate(DateTime dt) {
  const months = [
    'Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun',
    'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec',
  ];
  return '${dt.day} ${months[dt.month - 1]} ${dt.year}';
}
