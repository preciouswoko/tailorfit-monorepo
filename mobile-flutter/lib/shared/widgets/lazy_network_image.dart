import 'package:flutter/material.dart';
import '../themes/app_colors.dart';

/// Lazily loads a remote image with a branded TailorFit placeholder and
/// graceful fallback when the URL is missing or unavailable.
class LazyNetworkImage extends StatelessWidget {
  final String? url;
  final double? width;
  final double? height;
  final BoxFit fit;
  final Alignment alignment;
  final BorderRadius? borderRadius;
  final IconData placeholderIcon;

  const LazyNetworkImage({
    super.key,
    required this.url,
    this.width,
    this.height,
    this.fit = BoxFit.cover,
    this.alignment = Alignment.center,
    this.borderRadius,
    this.placeholderIcon = Icons.checkroom_outlined,
  });

  @override
  Widget build(BuildContext context) {
    final trimmed = url?.trim();
    Widget child;

    if (trimmed == null || trimmed.isEmpty) {
      child = _PlaceholderBox(icon: placeholderIcon);
    } else {
      child = Image.network(
        trimmed,
        width: width,
        height: height,
        fit: fit,
        alignment: alignment,
        gaplessPlayback: true,
        frameBuilder: (context, imageChild, frame, wasSynchronouslyLoaded) {
          if (wasSynchronouslyLoaded || frame != null) {
            return imageChild;
          }
          return _PlaceholderBox(icon: placeholderIcon, loading: true);
        },
        loadingBuilder: (context, imageChild, loadingProgress) {
          if (loadingProgress == null) return imageChild;
          return _PlaceholderBox(icon: placeholderIcon, loading: true);
        },
        errorBuilder: (_, __, ___) => _PlaceholderBox(icon: placeholderIcon),
      );
    }

    final sized = SizedBox(width: width, height: height, child: child);
    if (borderRadius != null) {
      return ClipRRect(borderRadius: borderRadius!, child: sized);
    }
    return sized;
  }
}

class _PlaceholderBox extends StatelessWidget {
  final IconData icon;
  final bool loading;

  const _PlaceholderBox({required this.icon, this.loading = false});

  @override
  Widget build(BuildContext context) {
    return DecoratedBox(
      decoration: BoxDecoration(
        gradient: LinearGradient(
          begin: Alignment.topLeft,
          end: Alignment.bottomRight,
          colors: [
            AppColors.ivory,
            AppColors.champagne.withValues(alpha: loading ? 0.35 : 0.22),
          ],
        ),
      ),
      child: Center(
        child: Icon(
          icon,
          size: 30,
          color: AppColors.oxblood.withValues(alpha: loading ? 0.45 : 0.3),
        ),
      ),
    );
  }
}
