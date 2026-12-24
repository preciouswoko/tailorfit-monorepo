import 'package:flutter/material.dart';

import '../../features/tailor_orders/domain/entities/tailor_order_entities.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';

/// Where the customer's fabric is after a cancelled order, worded for the
/// person looking at it.
class FabricReturnCard extends StatelessWidget {
  final FabricReturn fabricReturn;

  /// Formatted by the page, in local time.
  final String dueLabel;

  /// Takes the photo of the fabric. Given only to the tailor.
  final VoidCallback? onAddPhoto;

  const FabricReturnCard({
    super.key,
    required this.fabricReturn,
    required this.dueLabel,
    this.onAddPhoto,
  });

  bool get _isTailor => onAddPhoto != null;

  String get _message {
    if (fabricReturn.collectedAtUtc != null) {
      return _isTailor
          ? 'A rider has collected the fabric. There is nothing more to do.'
          : 'A rider has your fabric and is bringing it to you.';
    }
    if (fabricReturn.closedAtUtc != null) {
      return 'TailorFit Support has settled this.';
    }
    if (_isTailor) {
      return 'Give the fabric to the rider by $dueLabel, in whatever state it is in now, even if it has been cut.';
    }
    return 'Your tailor must hand your fabric to a rider by $dueLabel. It comes back in the state it is in now, so it may already be cut or partly sewn.';
  }

  @override
  Widget build(BuildContext context) {
    final showPhotoButton =
        _isTailor && fabricReturn.isWaiting && fabricReturn.photoNeeded;

    return Card(
      key: const Key('fabric_return_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.stretch,
          children: [
            Text(
              _isTailor ? "Return the customer's fabric" : 'Your fabric',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 6),
            Text(
              _message,
              style: AppTextStyles.body(fontSize: 13.5, color: AppColors.ink),
            ),
            if (_isTailor && fabricReturn.payoutsPaused) ...[
              const SizedBox(height: 10),
              Text(
                'Your payouts are paused until a rider collects this fabric.',
                key: const Key('fabric_return_payouts_paused'),
                style: AppTextStyles.label(
                  fontSize: 13,
                  color: AppColors.error,
                ),
              ),
            ],
            if (showPhotoButton) ...[
              const SizedBox(height: 10),
              Text(
                fabricReturn.payoutsPaused
                    ? 'First take a photo that shows its state.'
                    : 'First take a photo that shows its state. Without one, your payouts pause after the time above.',
                style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
              ),
              const SizedBox(height: 12),
              FilledButton.icon(
                key: const Key('fabric_return_photo_button'),
                style: FilledButton.styleFrom(
                  backgroundColor: AppColors.oxblood,
                  foregroundColor: AppColors.ivory,
                  minimumSize: const Size(double.infinity, 46),
                ),
                onPressed: onAddPhoto,
                icon: const Icon(Icons.camera_alt_outlined, size: 18),
                label: const Text('Photograph the fabric'),
              ),
            ],
          ],
        ),
      ),
    );
  }
}
