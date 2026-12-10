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

/// Overlay that blocks interaction with a translucent scrim and [RingTLoadingView].
class LoadingOverlay extends StatelessWidget {
  final bool isLoading;
  final String? message;
  final Widget child;

  const LoadingOverlay({
    super.key,
    required this.isLoading,
    required this.child,
    this.message,
  });

  @override
  Widget build(BuildContext context) {
    return Stack(
      children: [
        child,
        if (isLoading)
          Positioned.fill(
            child: ColoredBox(
              color: AppColors.ivory.withValues(alpha: 0.78),
              child: RingTLoadingView(message: message),
            ),
          ),
      ],
    );
  }
}
