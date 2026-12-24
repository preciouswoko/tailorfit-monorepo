import 'package:flutter/material.dart';

import '../../features/tailor_orders/domain/entities/tailor_order_entities.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';
import 'lazy_network_image.dart';

/// The latest photo the tailor took of the finished garment or the returned
/// fabric. Renders nothing when there is none.
class OrderPhotoCard extends StatelessWidget {
  final List<OrderPhoto> photos;
  final OrderPhotoKind kind;
  final String title;
  final String? note;

  const OrderPhotoCard({
    super.key,
    required this.photos,
    required this.kind,
    required this.title,
    this.note,
  });

  @override
  Widget build(BuildContext context) {
    final photo = photos.where((p) => p.kind == kind).lastOrNull;
    if (photo == null) return const SizedBox.shrink();
    final url = photo.url;

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(title, style: AppTextStyles.heading(fontSize: 17)),
            if (note != null) ...[
              const SizedBox(height: 4),
              Text(
                note!,
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
            ],
            const SizedBox(height: 10),
            if (url == null)
              Text(
                'This photo has been deleted.',
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              )
            else
              Semantics(
                button: true,
                label: '$title. Tap to enlarge.',
                child: InkWell(
                  key: Key('order_photo_${kind.apiValue}'),
                  borderRadius: BorderRadius.circular(12),
                  onTap: () => _enlarge(context, url),
                  child: LazyNetworkImage(
                    url: url,
                    height: 200,
                    borderRadius: BorderRadius.circular(12),
                  ),
                ),
              ),
          ],
        ),
      ),
    );
  }

  void _enlarge(BuildContext context, String url) {
    showDialog<void>(
      context: context,
      builder: (ctx) => Dialog(
        insetPadding: const EdgeInsets.all(12),
        clipBehavior: Clip.antiAlias,
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.end,
          children: [
            Flexible(
              child: InteractiveViewer(
                maxScale: 5,
                child: LazyNetworkImage(url: url, fit: BoxFit.contain),
              ),
            ),
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(),
              child: const Text('Close'),
            ),
          ],
        ),
      ),
    );
  }
}
