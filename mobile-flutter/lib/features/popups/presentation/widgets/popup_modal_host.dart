import 'dart:async';

import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/app_popup.dart';
import '../state/popup_providers.dart';

/// Wraps a role shell (Customer, Tailor, Rider) to fetch and show any active
/// admin-uploaded popup design targeting the signed-in user, once per campaign.
class PopupModalHost extends ConsumerStatefulWidget {
  final Widget child;

  const PopupModalHost({super.key, required this.child});

  @override
  ConsumerState<PopupModalHost> createState() => _PopupModalHostState();
}

class _PopupModalHostState extends ConsumerState<PopupModalHost> {
  String? _showingPopupId;

  @override
  void initState() {
    super.initState();
    Future.microtask(() {
      if (mounted) {
        ref.read(activePopupsProvider.notifier).load();
      }
    });
  }

  Future<void> _presentPopup(AppPopup popup) async {
    if (_showingPopupId == popup.popupId || !mounted) return;
    _showingPopupId = popup.popupId;

    final actionRoute = await showDialog<String?>(
      context: context,
      barrierDismissible: true,
      builder: (_) => PopupCampaignDialog(popup: popup),
    );

    if (!mounted) return;
    _showingPopupId = null;
    unawaited(ref.read(activePopupsProvider.notifier).dismiss(popup.popupId));

    if (actionRoute != null &&
        actionRoute.startsWith('/') &&
        !actionRoute.startsWith('//')) {
      context.push(actionRoute);
    }
  }

  @override
  Widget build(BuildContext context) {
    ref.listen<List<AppPopup>>(activePopupsProvider, (_, next) {
      if (next.isNotEmpty && _showingPopupId == null && mounted) {
        WidgetsBinding.instance.addPostFrameCallback((_) {
          if (mounted && next.isNotEmpty && _showingPopupId == null) {
            _presentPopup(next.first);
          }
        });
      }
    });

    return widget.child;
  }
}

class PopupCampaignDialog extends StatelessWidget {
  final AppPopup popup;

  const PopupCampaignDialog({super.key, required this.popup});

  @override
  Widget build(BuildContext context) {
    final hasTitle = popup.title != null && popup.title!.trim().isNotEmpty;
    final hasBody = popup.body != null && popup.body!.trim().isNotEmpty;

    return Dialog(
      key: Key('popup_modal_${popup.popupId}'),
      backgroundColor: AppColors.card,
      insetPadding: const EdgeInsets.symmetric(horizontal: 24, vertical: 32),
      shape: RoundedRectangleBorder(borderRadius: BorderRadius.circular(20)),
      clipBehavior: Clip.antiAlias,
      child: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Stack(
              children: [
                if (popup.imageUrl != null && popup.imageUrl!.trim().isNotEmpty)
                  ConstrainedBox(
                    constraints: const BoxConstraints(maxHeight: 380),
                    child: SizedBox(
                      width: double.infinity,
                      child: LazyNetworkImage(
                        url: popup.imageUrl!,
                        fit: BoxFit.cover,
                      ),
                    ),
                  )
                else
                  Container(
                    height: 180,
                    color: AppColors.oxblood,
                    alignment: Alignment.center,
                    child: const Icon(
                      Icons.campaign_outlined,
                      size: 56,
                      color: AppColors.champagne,
                    ),
                  ),
                Positioned(
                  top: 10,
                  right: 10,
                  child: Material(
                    color: AppColors.oxblood.withValues(alpha: 0.85),
                    shape: const CircleBorder(),
                    child: IconButton(
                      key: const Key('popup_close_button'),
                      tooltip: 'Close',
                      icon: const Icon(
                        Icons.close,
                        color: AppColors.ivory,
                        size: 20,
                      ),
                      onPressed: () => Navigator.of(context).pop(null),
                    ),
                  ),
                ),
              ],
            ),
            if (hasTitle || hasBody || popup.hasCta)
              Padding(
                padding: const EdgeInsets.all(20),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    if (hasTitle) ...[
                      Text(
                        popup.title!.trim(),
                        style: AppTextStyles.heading(fontSize: 20),
                        textAlign: TextAlign.center,
                      ),
                      const SizedBox(height: 8),
                    ],
                    if (hasBody) ...[
                      Text(
                        popup.body!.trim(),
                        style: AppTextStyles.body(
                          fontSize: 14,
                          color: AppColors.muted,
                        ),
                        textAlign: TextAlign.center,
                      ),
                      const SizedBox(height: 16),
                    ],
                    if (popup.hasCta)
                      ElevatedButton(
                        key: const Key('popup_cta_button'),
                        style: ElevatedButton.styleFrom(
                          backgroundColor: AppColors.gold,
                          foregroundColor: AppColors.ivory,
                          padding: const EdgeInsets.symmetric(vertical: 14),
                          shape: RoundedRectangleBorder(
                            borderRadius: BorderRadius.circular(12),
                          ),
                        ),
                        onPressed: () =>
                            Navigator.of(context).pop(popup.ctaRoute!.trim()),
                        child: Text(
                          popup.ctaLabel!.trim(),
                          style: AppTextStyles.label(
                            fontSize: 14,
                            color: AppColors.ivory,
                            fontWeight: FontWeight.w600,
                          ),
                        ),
                      ),
                  ],
                ),
              ),
          ],
        ),
      ),
    );
  }
}
