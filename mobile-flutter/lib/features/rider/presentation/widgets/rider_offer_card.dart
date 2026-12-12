import 'package:flutter/material.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/rider_entities.dart';

/// Loud, accessible delivery job offer card displaying areas only (never street
/// addresses), distance in km, rider pay in naira, and a live countdown.
class RiderOfferCard extends StatelessWidget {
  final RiderTripOffer offer;
  final DateTime nowUtc;
  final bool isBusy;
  final bool highlighted;
  final VoidCallback onAccept;
  final VoidCallback onDecline;

  const RiderOfferCard({
    super.key,
    required this.offer,
    required this.nowUtc,
    required this.isBusy,
    required this.highlighted,
    required this.onAccept,
    required this.onDecline,
  });

  @override
  Widget build(BuildContext context) {
    final secondsLeft = offer.secondsRemainingAt(nowUtc);
    final km = (offer.distanceMeters / 1000).toStringAsFixed(1);
    final urgent = secondsLeft <= 10;

    return Card(
      key: Key('rider_offer_card_${offer.offerId}'),
      margin: EdgeInsets.zero,
      shape: RoundedRectangleBorder(
        borderRadius: BorderRadius.circular(16),
        side: BorderSide(
          color: highlighted ? AppColors.gold : AppColors.oxblood,
          width: highlighted ? 2.5 : 1.5,
        ),
      ),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Container(
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 4,
                  ),
                  decoration: BoxDecoration(
                    color: AppColors.oxblood,
                    borderRadius: BorderRadius.circular(20),
                  ),
                  child: Text(
                    offer.riderKindLabel,
                    style: AppTextStyles.label(
                      fontSize: 12,
                      color: AppColors.champagne,
                    ),
                  ),
                ),
                const Spacer(),
                Container(
                  key: Key('rider_offer_countdown_${offer.offerId}'),
                  padding: const EdgeInsets.symmetric(
                    horizontal: 10,
                    vertical: 4,
                  ),
                  decoration: BoxDecoration(
                    color: urgent
                        ? AppColors.errorSurface
                        : AppColors.champagne.withValues(alpha: 0.35),
                    borderRadius: BorderRadius.circular(20),
                  ),
                  child: Row(
                    mainAxisSize: MainAxisSize.min,
                    children: [
                      Icon(
                        Icons.timer_outlined,
                        size: 14,
                        color: urgent ? AppColors.error : AppColors.oxblood,
                      ),
                      const SizedBox(width: 4),
                      Text(
                        '${secondsLeft}s',
                        style: AppTextStyles.label(
                          fontSize: 12.5,
                          color: urgent ? AppColors.error : AppColors.oxblood,
                        ),
                      ),
                    ],
                  ),
                ),
              ],
            ),
            const SizedBox(height: 12),
            Text(
              'You earn ${CurrencyFormatter.formatNaira(offer.riderPayMinor)}',
              style: AppTextStyles.heading(
                fontSize: 22,
                color: AppColors.oxblood,
              ),
            ),
            const SizedBox(height: 6),
            Row(
              children: [
                const Icon(
                  Icons.route_outlined,
                  size: 18,
                  color: AppColors.gold,
                ),
                const SizedBox(width: 6),
                Expanded(
                  child: Text(
                    '${offer.fromArea} → ${offer.toArea}',
                    style: AppTextStyles.body(
                      fontSize: 15,
                      fontWeight: FontWeight.w600,
                      color: AppColors.ink,
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 4),
            Text(
              '$km km • Full addresses appear after you accept',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 14),
            Row(
              children: [
                Expanded(
                  child: OutlinedButton(
                    key: Key('decline_offer_button_${offer.offerId}'),
                    style: OutlinedButton.styleFrom(
                      minimumSize: const Size(0, 50),
                      foregroundColor: AppColors.ink,
                      side: const BorderSide(color: AppColors.border),
                    ),
                    onPressed: isBusy ? null : onDecline,
                    child: const Text('Decline'),
                  ),
                ),
                const SizedBox(width: 10),
                Expanded(
                  flex: 2,
                  child: FilledButton(
                    key: Key('accept_offer_button_${offer.offerId}'),
                    style: FilledButton.styleFrom(
                      minimumSize: const Size(0, 50),
                      backgroundColor: AppColors.oxblood,
                      foregroundColor: AppColors.champagne,
                    ),
                    onPressed: isBusy ? null : onAccept,
                    child: Text(isBusy ? 'Accepting...' : 'Accept job'),
                  ),
                ),
              ],
            ),
          ],
        ),
      ),
    );
  }
}
