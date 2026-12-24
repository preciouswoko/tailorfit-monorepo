import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../auth/presentation/state/auth_controller.dart';
import '../state/review_providers.dart';
import 'write_review_sheet.dart';

/// Card shown on a Customer's Delivered or Completed order allowing them to
/// submit or update their verified review with rating, garment condition,
/// comment, and uploaded photos of what they received.
class OrderReviewCard extends ConsumerWidget {
  final String orderId;
  final String? designId;

  const OrderReviewCard({
    super.key,
    required this.orderId,
    this.designId,
  });

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final session = ref.watch(authControllerProvider).session;
    if (session == null) return const SizedBox.shrink();

    final reviewAsync = ref.watch(orderReviewProvider(orderId));

    return reviewAsync.when(
      loading: () => const SizedBox.shrink(),
      error: (_, __) => const SizedBox.shrink(),
      data: (review) {
        return Card(
          key: const Key('order_review_card'),
          margin: EdgeInsets.zero,
          child: Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Row(
                  children: [
                    const Icon(
                      Icons.rate_review_outlined,
                      size: 20,
                      color: AppColors.oxblood,
                    ),
                    const SizedBox(width: 8),
                    Expanded(
                      child: Text(
                        review == null
                            ? 'Rate & review your garment'
                            : 'Your garment review',
                        style: AppTextStyles.heading(fontSize: 17),
                      ),
                    ),
                  ],
                ),
                const SizedBox(height: 6),
                if (review == null) ...[
                  Text(
                    'Tell other customers how your outfit arrived, rate the quality, and upload photos of what you got.',
                    style: AppTextStyles.body(
                      fontSize: 13,
                      color: AppColors.muted,
                    ),
                  ),
                  const SizedBox(height: 12),
                  FilledButton.icon(
                    key: const Key('open_write_review_button'),
                    style: FilledButton.styleFrom(
                      backgroundColor: AppColors.oxblood,
                      foregroundColor: AppColors.champagne,
                    ),
                    icon: const Icon(Icons.star_outline_rounded, size: 18),
                    label: const Text('Write review & upload photo'),
                    onPressed: () async {
                      final saved = await WriteReviewSheet.show(
                        context,
                        orderId: orderId,
                        designId: designId,
                      );
                      if (saved == true && context.mounted) {
                        ScaffoldMessenger.of(context).showSnackBar(
                          const SnackBar(
                            content: Text('Thanks! Your review has been posted.'),
                          ),
                        );
                      }
                    },
                  ),
                ] else ...[
                  Row(
                    children: [
                      for (var i = 1; i <= 5; i++)
                        Icon(
                          i <= review.rating
                              ? Icons.star_rounded
                              : Icons.star_outline_rounded,
                          size: 18,
                          color: AppColors.gold,
                        ),
                      const SizedBox(width: 8),
                      Text(
                        review.condition.shortLabel,
                        style: AppTextStyles.label(
                          fontSize: 12.5,
                          color: AppColors.oxblood,
                        ),
                      ),
                    ],
                  ),
                  if (review.comment != null &&
                      review.comment!.trim().isNotEmpty) ...[
                    const SizedBox(height: 6),
                    Text(
                      review.comment!.trim(),
                      style: AppTextStyles.body(fontSize: 13.5),
                    ),
                  ],
                  if (review.photos.isNotEmpty) ...[
                    const SizedBox(height: 8),
                    SizedBox(
                      height: 64,
                      child: ListView.separated(
                        scrollDirection: Axis.horizontal,
                        itemCount: review.photos.length,
                        separatorBuilder: (_, __) => const SizedBox(width: 8),
                        itemBuilder: (_, i) => LazyNetworkImage(
                          url: review.photos[i].url,
                          width: 64,
                          height: 64,
                          borderRadius: BorderRadius.circular(10),
                        ),
                      ),
                    ),
                  ],
                  const SizedBox(height: 10),
                  OutlinedButton.icon(
                    key: const Key('edit_order_review_button'),
                    icon: const Icon(Icons.edit_outlined, size: 16),
                    label: const Text('Edit review or add photos'),
                    onPressed: () async {
                      final saved = await WriteReviewSheet.show(
                        context,
                        orderId: orderId,
                        designId: designId,
                        existing: review,
                      );
                      if (saved == true && context.mounted) {
                        ScaffoldMessenger.of(context).showSnackBar(
                          const SnackBar(content: Text('Review updated.')),
                        );
                      }
                    },
                  ),
                ],
              ],
            ),
          ),
        );
      },
    );
  }
}
