import 'dart:ui' as ui;

import 'package:flutter/foundation.dart';
import 'package:flutter/material.dart';
import 'package:flutter_map/flutter_map.dart';

import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';

/// Shared OpenStreetMap tile layer for TailorFit maps when Google Maps is not
/// configured. In Flutter widget tests, uses a silent in-memory 1×1 tile so
/// tests never make live HTTP calls.
TileLayer buildOsmTileLayer() {
  final inWidgetTest = WidgetsBinding.instance.runtimeType
      .toString()
      .contains('TestWidgetsFlutterBinding');
  return TileLayer(
    urlTemplate: 'https://tile.openstreetmap.org/{z}/{x}/{y}.png',
    userAgentPackageName: 'com.tailorfit.tailorfit_mobile',
    maxZoom: 19,
    tileProvider:
        inWidgetTest ? _SilentTestTileProvider() : NetworkTileProvider(),
  );
}

/// Compact attribution chip required by OpenStreetMap's tile usage policy.
class OsmAttributionChip extends StatelessWidget {
  const OsmAttributionChip({super.key});

  @override
  Widget build(BuildContext context) {
    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
      decoration: BoxDecoration(
        color: AppColors.ivory.withValues(alpha: 0.88),
        borderRadius: BorderRadius.circular(6),
      ),
      child: Text(
        '© OpenStreetMap',
        style: AppTextStyles.label(
          fontSize: 9.5,
          color: AppColors.muted,
        ),
      ),
    );
  }
}

/// Branded circular pin badge used on OpenStreetMap overlays.
class OsmPinMarker extends StatelessWidget {
  final IconData icon;
  final Color backgroundColor;
  final Color iconColor;
  final String? label;
  final double opacity;

  const OsmPinMarker({
    super.key,
    required this.icon,
    required this.backgroundColor,
    required this.iconColor,
    this.label,
    this.opacity = 1.0,
  });

  @override
  Widget build(BuildContext context) {
    return Opacity(
      opacity: opacity,
      child: Column(
        mainAxisSize: MainAxisSize.min,
        children: [
          if (label != null && label!.trim().isNotEmpty)
            Container(
              padding: const EdgeInsets.symmetric(horizontal: 6, vertical: 2),
              margin: const EdgeInsets.only(bottom: 2),
              decoration: BoxDecoration(
                color: AppColors.ink.withValues(alpha: 0.85),
                borderRadius: BorderRadius.circular(8),
              ),
              child: Text(
                label!,
                maxLines: 1,
                overflow: TextOverflow.ellipsis,
                style: AppTextStyles.label(
                  fontSize: 9.5,
                  color: AppColors.ivory,
                  fontWeight: FontWeight.w600,
                ),
              ),
            ),
          Container(
            width: 34,
            height: 34,
            decoration: BoxDecoration(
              color: backgroundColor,
              shape: BoxShape.circle,
              border: Border.all(color: AppColors.ivory, width: 2),
              boxShadow: [
                BoxShadow(
                  color: AppColors.ink.withValues(alpha: 0.25),
                  blurRadius: 6,
                  offset: const Offset(0, 2),
                ),
              ],
            ),
            child: Icon(icon, size: 18, color: iconColor),
          ),
        ],
      ),
    );
  }
}

/// 1×1 transparent PNG used only inside `flutter test` so `FlutterMap` renders
/// without attempting live HTTP tile fetches.
class _SilentTestTileProvider extends TileProvider {
  static final Uint8List _transparentPng = Uint8List.fromList(const <int>[
    0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
    0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
    0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x00, 0x01,
    0x08, 0x06, 0x00, 0x00, 0x00, 0x1F, 0x15, 0xC4,
    0x89, 0x00, 0x00, 0x00, 0x0A, 0x49, 0x44, 0x41,
    0x54, 0x78, 0x9C, 0x63, 0x00, 0x01, 0x00, 0x00,
    0x05, 0x00, 0x01, 0x0D, 0x0A, 0x2D, 0xB4, 0x00,
    0x00, 0x00, 0x00, 0x49, 0x45, 0x4E, 0x44, 0xAE,
    0x42, 0x60, 0x82,
  ]);

  @override
  ImageProvider<Object> getImage(
    TileCoordinates coordinates,
    TileLayer options,
  ) =>
      _MemoryByteImageProvider(_transparentPng);
}

class _MemoryByteImageProvider
    extends ImageProvider<_MemoryByteImageProvider> {
  final Uint8List bytes;

  const _MemoryByteImageProvider(this.bytes);

  @override
  Future<_MemoryByteImageProvider> obtainKey(ImageConfiguration configuration) {
    return SynchronousFuture<_MemoryByteImageProvider>(this);
  }

  @override
  ImageStreamCompleter loadImage(
    _MemoryByteImageProvider key,
    ImageDecoderCallback decode,
  ) {
    return MultiFrameImageStreamCompleter(
      codec: ui.ImmutableBuffer.fromUint8List(bytes).then(decode),
      scale: 1.0,
    );
  }
}
