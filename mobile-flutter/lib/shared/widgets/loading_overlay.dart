import 'package:flutter/material.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';
import 'ring_t_loader.dart';

/// Standard full-area loading view using the official Ring-T loader.
class RingTLoadingView extends StatelessWidget {
  final String? message;
  final bool darkSurface;
  final double size;

  const RingTLoadingView({
    super.key,
    this.message,
    this.darkSurface = false,
    this.size = 72,
  });

  @override
  Widget build(BuildContext context) {
    return Center(
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          RingTLoader(size: size, darkSurface: darkSurface),
          if (message != null) ...[
            const SizedBox(height: 16),
            Text(
              message!,
              style: AppTextStyles.body(
                color: darkSurface ? AppColors.champagne : AppColors.muted,
              ),
              textAlign: TextAlign.center,
            ),
          ],
        ],
      ),
    );
  }
}
