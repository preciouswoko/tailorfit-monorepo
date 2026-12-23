import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/tailorfit_button.dart';

/// Explains sharing and holds its buttons.
class WishlistShareCard extends StatelessWidget {
  final bool isShared;
  final bool isBusy;
  final VoidCallback onShareWhatsApp;
  final VoidCallback onCopyLink;
  final VoidCallback onStopSharing;

  const WishlistShareCard({
    super.key,
    required this.isShared,
    required this.isBusy,
    required this.onShareWhatsApp,
    required this.onCopyLink,
    required this.onStopSharing,
  });

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    final accent = isDark ? AppColors.champagne : AppColors.oxblood;

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Let someone treat you',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 6),
            Text(
              'Anyone with your link can see this list and pay for an item. '
              'They don\'t need the app or an account. They see your first '
              'name, never your address, phone number or measurements.',
              style: AppTextStyles.body(
                fontSize: 13,
                color: isDark ? AppColors.darkMuted : AppColors.muted,
              ),
            ),
            const SizedBox(height: 14),
            TailorFitPrimaryButton(
              key: const Key('wishlist_share_whatsapp'),
              label: 'Share on WhatsApp',
              isLoading: isBusy,
              onPressed: onShareWhatsApp,
            ),
            const SizedBox(height: 4),
            Wrap(
              spacing: 8,
              children: [
                TextButton.icon(
                  key: const Key('wishlist_copy_link'),
                  onPressed: isBusy ? null : onCopyLink,
                  style: TextButton.styleFrom(foregroundColor: accent),
                  icon: const Icon(Icons.link_rounded, size: 18),
                  label: const Text('Copy link'),
                ),
                if (isShared)
                  TextButton(
                    key: const Key('wishlist_stop_sharing'),
                    onPressed: isBusy ? null : onStopSharing,
                    style: TextButton.styleFrom(foregroundColor: accent),
                    child: const Text('Stop sharing'),
                  ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
