import 'package:flutter/material.dart';

import '../themes/app_colors.dart';
import 'lazy_network_image.dart';

/// Full-screen photos that can be swiped and pinched to zoom.
class PhotoLightbox extends StatefulWidget {
  final String title;
  final List<String> urls;
  final int initialIndex;

  const PhotoLightbox({
    super.key,
    required this.title,
    required this.urls,
    this.initialIndex = 0,
  });

  static Future<void> open(
    BuildContext context, {
    required String title,
    required List<String> urls,
    int initialIndex = 0,
  }) {
    return Navigator.of(context).push(
      MaterialPageRoute<void>(
        fullscreenDialog: true,
        builder: (_) => PhotoLightbox(
          title: title,
          urls: urls,
          initialIndex: initialIndex,
        ),
      ),
    );
  }

  @override
  State<PhotoLightbox> createState() => _PhotoLightboxState();
}

class _PhotoLightboxState extends State<PhotoLightbox> {
  late final PageController _pages =
      PageController(initialPage: widget.initialIndex);

  @override
  void dispose() {
    _pages.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: AppColors.ink,
      appBar: AppBar(
        backgroundColor: AppColors.ink,
        foregroundColor: AppColors.ivory,
        title: Text(widget.title),
      ),
      body: PageView.builder(
        controller: _pages,
        itemCount: widget.urls.length,
        itemBuilder: (_, index) => InteractiveViewer(
          minScale: 1.0,
          maxScale: 4.0,
          child: Center(
            child: LazyNetworkImage(
              url: widget.urls[index],
              fit: BoxFit.contain,
            ),
          ),
        ),
      ),
    );
  }
}
