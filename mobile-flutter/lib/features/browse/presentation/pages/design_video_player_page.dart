import 'package:flutter/material.dart';
import 'package:video_player/video_player.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../cart/presentation/widgets/add_to_cart_button.dart';
import '../../../wishlist/presentation/widgets/wishlist_heart_button.dart';
import '../../domain/entities/catalogue_entities.dart';

/// Full-screen video player for an optional design showcase video.
/// When [design] is supplied, customers can also add to cart or order straight
/// from the video screen. When opened by a tailor in preview mode, only the
/// video player is shown.
class DesignVideoPlayerPage extends StatefulWidget {
  final String title;
  final String videoUrl;
  final DesignDetail? design;
  final String? designIdeaId;
  final VoidCallback? onOrderNow;

  const DesignVideoPlayerPage({
    super.key,
    required this.title,
    required this.videoUrl,
    this.design,
    this.designIdeaId,
    this.onOrderNow,
  });

  @override
  State<DesignVideoPlayerPage> createState() => _DesignVideoPlayerPageState();
}

class _DesignVideoPlayerPageState extends State<DesignVideoPlayerPage> {
  VideoPlayerController? _controller;
  bool _loading = true;
  bool _muted = false;
  String? _error;

  @override
  void initState() {
    super.initState();
    _initController();
  }

  Future<void> _initController() async {
    setState(() {
      _loading = true;
      _error = null;
    });
    final prev = _controller;
    _controller = null;
    await prev?.dispose();

    final ctrl = VideoPlayerController.networkUrl(Uri.parse(widget.videoUrl));
    try {
      await ctrl.initialize();
      await ctrl.setLooping(true);
      await ctrl.setVolume(_muted ? 0.0 : 1.0);
      await ctrl.play();
      if (!mounted) {
        await ctrl.dispose();
        return;
      }
      ctrl.addListener(_onPlayerTick);
      setState(() {
        _controller = ctrl;
        _loading = false;
      });
    } catch (_) {
      await ctrl.dispose();
      if (!mounted) return;
      setState(() {
        _loading = false;
        _error = 'Could not play this video right now. Check your connection and try again.';
      });
    }
  }

  void _onPlayerTick() {
    if (mounted) setState(() {});
  }

  @override
  void dispose() {
    _controller?.removeListener(_onPlayerTick);
    _controller?.dispose();
    super.dispose();
  }

  void _togglePlayPause() {
    final ctrl = _controller;
    if (ctrl == null || !ctrl.value.isInitialized) return;
    if (ctrl.value.isPlaying) {
      ctrl.pause();
    } else {
      ctrl.play();
    }
    setState(() {});
  }

  void _toggleMute() {
    final ctrl = _controller;
    _muted = !_muted;
    ctrl?.setVolume(_muted ? 0.0 : 1.0);
    setState(() {});
  }

  String _formatDuration(Duration d) {
    final totalSec = d.inSeconds.clamp(0, 36000);
    final mins = (totalSec ~/ 60).toString().padLeft(2, '0');
    final secs = (totalSec % 60).toString().padLeft(2, '0');
    return '$mins:$secs';
  }

  @override
  Widget build(BuildContext context) {
    final ctrl = _controller;
    final design = widget.design;
    final initialized = ctrl != null && ctrl.value.isInitialized;
    final isPlaying = initialized && ctrl.value.isPlaying;

    return Scaffold(
      backgroundColor: AppColors.ink,
      appBar: AppBar(
        backgroundColor: AppColors.ink,
        foregroundColor: AppColors.ivory,
        title: Text(
          widget.title,
          maxLines: 1,
          overflow: TextOverflow.ellipsis,
        ),
        actions: [
          if (design != null) WishlistHeartButton(designId: design.designId),
        ],
      ),
      body: Column(
        children: [
          Expanded(
            child: _loading
                ? const Center(
                    child: RingTLoadingView(message: 'Loading video…'),
                  )
                : _error != null
                    ? Center(
                        child: Padding(
                          padding: const EdgeInsets.all(24),
                          child: Column(
                            mainAxisSize: MainAxisSize.min,
                            children: [
                              const Icon(
                                Icons.videocam_off_outlined,
                                size: 48,
                                color: AppColors.champagne,
                              ),
                              const SizedBox(height: 12),
                              Text(
                                _error!,
                                textAlign: TextAlign.center,
                                style: AppTextStyles.body(
                                  color: AppColors.ivory,
                                  fontSize: 14,
                                ),
                              ),
                              const SizedBox(height: 16),
                              OutlinedButton.icon(
                                style: OutlinedButton.styleFrom(
                                  foregroundColor: AppColors.champagne,
                                  side: const BorderSide(
                                    color: AppColors.champagne,
                                  ),
                                ),
                                onPressed: _initController,
                                icon: const Icon(Icons.refresh),
                                label: const Text('Try Again'),
                              ),
                            ],
                          ),
                        ),
                      )
                    : Stack(
                        alignment: Alignment.center,
                        children: [
                          GestureDetector(
                            onTap: _togglePlayPause,
                            behavior: HitTestBehavior.opaque,
                            child: Center(
                              child: AspectRatio(
                                aspectRatio: ctrl!.value.aspectRatio > 0
                                    ? ctrl.value.aspectRatio
                                    : 9 / 16,
                                child: VideoPlayer(ctrl),
                              ),
                            ),
                          ),
                          if (!isPlaying)
                            IgnorePointer(
                              child: Container(
                                padding: const EdgeInsets.all(14),
                                decoration: BoxDecoration(
                                  color: AppColors.ink.withValues(alpha: 0.6),
                                  shape: BoxShape.circle,
                                ),
                                child: const Icon(
                                  Icons.play_arrow_rounded,
                                  color: AppColors.champagne,
                                  size: 46,
                                ),
                              ),
                            ),
                          if (ctrl.value.isBuffering)
                            const CircularProgressIndicator(
                              color: AppColors.champagne,
                            ),
                          Positioned(
                            left: 14,
                            right: 14,
                            bottom: 12,
                            child: Container(
                              padding: const EdgeInsets.symmetric(
                                horizontal: 12,
                                vertical: 8,
                              ),
                              decoration: BoxDecoration(
                                color: AppColors.ink.withValues(alpha: 0.72),
                                borderRadius: BorderRadius.circular(14),
                              ),
                              child: Column(
                                mainAxisSize: MainAxisSize.min,
                                children: [
                                  VideoProgressIndicator(
                                    ctrl,
                                    allowScrubbing: true,
                                    colors: const VideoProgressColors(
                                      playedColor: AppColors.gold,
                                      bufferedColor: AppColors.champagne,
                                      backgroundColor: AppColors.muted,
                                    ),
                                  ),
                                  const SizedBox(height: 6),
                                  Row(
                                    children: [
                                      IconButton(
                                        padding: EdgeInsets.zero,
                                        constraints: const BoxConstraints(
                                          minWidth: 34,
                                          minHeight: 34,
                                        ),
                                        icon: Icon(
                                          isPlaying
                                              ? Icons.pause_rounded
                                              : Icons.play_arrow_rounded,
                                          color: AppColors.ivory,
                                        ),
                                        onPressed: _togglePlayPause,
                                      ),
                                      const SizedBox(width: 6),
                                      Text(
                                        '${_formatDuration(ctrl.value.position)} / ${_formatDuration(ctrl.value.duration)}',
                                        style: AppTextStyles.label(
                                          fontSize: 12,
                                          color: AppColors.ivory,
                                        ),
                                      ),
                                      const Spacer(),
                                      IconButton(
                                        padding: EdgeInsets.zero,
                                        constraints: const BoxConstraints(
                                          minWidth: 34,
                                          minHeight: 34,
                                        ),
                                        icon: Icon(
                                          _muted
                                              ? Icons.volume_off_rounded
                                              : Icons.volume_up_rounded,
                                          color: AppColors.ivory,
                                        ),
                                        onPressed: _toggleMute,
                                      ),
                                    ],
                                  ),
                                ],
                              ),
                            ),
                          ),
                        ],
                      ),
          ),
          if (design != null)
            Container(
              padding: const EdgeInsets.fromLTRB(16, 12, 16, 16),
              decoration: const BoxDecoration(
                color: AppColors.card,
                border: Border(top: BorderSide(color: AppColors.border)),
              ),
              child: SafeArea(
                top: false,
                child: Column(
                  mainAxisSize: MainAxisSize.min,
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      children: [
                        Expanded(
                          child: Text(
                            design.title,
                            maxLines: 1,
                            overflow: TextOverflow.ellipsis,
                            style: AppTextStyles.heading(fontSize: 16),
                          ),
                        ),
                        const SizedBox(width: 8),
                        Text(
                          CurrencyFormatter.formatNaira(design.priceMinor),
                          style: AppTextStyles.heading(
                            fontSize: 16,
                            color: AppColors.gold,
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 10),
                    Row(
                      children: [
                        if (design.isAvailable) ...[
                          Expanded(
                            child: AddToCartButton(
                              design: design,
                              designIdeaId: widget.designIdeaId,
                            ),
                          ),
                          const SizedBox(width: 10),
                        ],
                        Expanded(
                          child: TailorFitPrimaryButton(
                            label: design.isAvailable
                                ? 'Order now'
                                : 'Currently unavailable',
                            onPressed: design.isAvailable
                                ? widget.onOrderNow
                                : null,
                          ),
                        ),
                      ],
                    ),
                  ],
                ),
              ),
            ),
        ],
      ),
    );
  }
}
