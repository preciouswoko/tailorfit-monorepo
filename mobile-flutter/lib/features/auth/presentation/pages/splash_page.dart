import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/ring_t_loader.dart';

/// Oxblood splash screen shown while restoring secure session on app start.
class SplashPage extends StatelessWidget {
  const SplashPage({super.key});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppColors.oxblood,
      body: Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            const RingTLoader(size: 108, darkSurface: true),
            const SizedBox(height: 24),
            Text(
              'TAILORFIT',
              style: AppTextStyles.display(
                fontSize: 32,
                color: AppColors.champagne,
              ).copyWith(letterSpacing: 4),
            ),
            const SizedBox(height: 8),
            Text(
              'Precision Bespoke. Tailored to You.',
              style: AppTextStyles.body(
                fontSize: 13,
                color: AppColors.ivory.withValues(alpha: 0.85),
              ),
            ),
          ],
        ),
      ),
    );
  }
}
