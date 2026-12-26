import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';

/// Shown before the first scan photo: loose cloth is measured as body, so the
/// scan refuses it.
class ScanFittedClothesTip extends StatelessWidget {
  const ScanFittedClothesTip({super.key});

  @override
  Widget build(BuildContext context) {
    return Row(
      key: const Key('scan_fitted_clothes_tip'),
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        const Icon(Icons.checkroom_outlined,
            size: 20, color: AppColors.oxblood),
        const SizedBox(width: 8),
        Expanded(
          child: Text(
            'Wear fitted clothes (leggings or shorts and a fitted top), tie '
            'long hair off your neck, and stand in a relaxed A-pose with empty '
            'hands slightly away from your sides (no hands on hips). Loose '
            'clothes make your measurements too big, so we will ask you to '
            'retake the photos. If you prefer not to, enter your measurements '
            'yourself.',
            style: AppTextStyles.body(fontSize: 12.5, color: AppColors.ink),
          ),
        ),
      ],
    );
  }
}
