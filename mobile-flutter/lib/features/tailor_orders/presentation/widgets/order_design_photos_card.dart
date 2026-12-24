import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../../../shared/widgets/photo_lightbox.dart';

/// Photos of the design the customer picked, so the tailor knows what to sew.
class OrderDesignPhotosCard extends StatelessWidget {
  static const String _title = 'What the customer picked';

  final List<String> photoUrls;

  const OrderDesignPhotosCard({super.key, required this.photoUrls});

  Widget _photo(BuildContext context, int index, {double? size}) {
    return Semantics(
      button: true,
      label: 'Open design photo ${index + 1} of ${photoUrls.length}',
      child: InkWell(
        key: Key('order_design_photo_$index'),
        borderRadius: BorderRadius.circular(12),
        onTap: () => PhotoLightbox.open(
          context,
          title: _title,
          urls: photoUrls,
          initialIndex: index,
        ),
        child: LazyNetworkImage(
          url: photoUrls[index],
          width: size ?? double.infinity,
          height: size ?? 260,
          fit: size == null ? BoxFit.contain : BoxFit.cover,
          borderRadius: BorderRadius.circular(12),
        ),
      ),
    );
  }

  @override
  Widget build(BuildContext context) {
    return Card(
      key: const Key('order_design_photos_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(_title, style: AppTextStyles.heading(fontSize: 18)),
            const SizedBox(height: 2),
            Text(
              'Tap a photo to see it full screen and zoom in.',
              style: AppTextStyles.body(fontSize: 12.5, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            _photo(context, 0),
            if (photoUrls.length > 1) ...[
              const SizedBox(height: 10),
              SizedBox(
                height: 72,
                child: ListView.separated(
                  scrollDirection: Axis.horizontal,
                  itemCount: photoUrls.length - 1,
                  separatorBuilder: (_, __) => const SizedBox(width: 8),
                  itemBuilder: (context, index) =>
                      _photo(context, index + 1, size: 72),
                ),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
