import 'package:flutter/material.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/wishlist_entities.dart';

/// One saved design, what it's waiting for, and the customer's next step.
class WishlistItemCard extends StatelessWidget {
  final WishlistItem item;
  final VoidCallback onOpen;
  final VoidCallback onRemove;

  /// Fills in measurements and delivery for this design.
  final VoidCallback onAddDetails;

  /// Opens the order placed for this design.
  final VoidCallback onOpenOrder;

  /// Optional: returns an unclaimed gift so the well-wisher gets a refund.
  final VoidCallback? onReturnGift;

  const WishlistItemCard({
    super.key,
    required this.item,
    required this.onOpen,
    required this.onRemove,
    required this.onAddDetails,
    required this.onOpenOrder,
    this.onReturnGift,
  });

  String get _statusText => switch (item.status) {
        WishlistItemStatus.needsDetails =>
          'Anyone with your link can gift this design now — or add your size and delivery details first.',
        WishlistItemStatus.waitingForTailor =>
          'Waiting for the tailor to accept. Anyone with your link can gift the design now.',
        WishlistItemStatus.readyToPay => 'Ready to be paid for.',
        WishlistItemStatus.gifted => item.orderId == null
            ? 'Gifted by ${item.giftedByName ?? 'a friend'} (${CurrencyFormatter.formatNaira(item.giftedAmountMinor ?? item.priceMinor ?? 0)} paid). Add your size and delivery details to claim it.'
            : 'Gifted by ${item.giftedByName ?? 'a friend'}. Open your order to check status or pay any delivery balance.',
        WishlistItemStatus.paid => 'Paid. Your order is under way.',
        WishlistItemStatus.unavailable =>
          'This design can no longer be ordered.',
      };

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    final mutedColor = isDark ? AppColors.darkMuted : AppColors.muted;
    final amount = item.amountToPayMinor ?? item.priceMinor;

    return Card(
      key: Key('wishlist_item_${item.designId}'),
      clipBehavior: Clip.antiAlias,
      child: InkWell(
        onTap: item.status == WishlistItemStatus.unavailable ? null : onOpen,
        child: Padding(
          padding: const EdgeInsets.all(12),
          child: Row(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              LazyNetworkImage(
                url: item.coverPhotoUrl,
                width: 84,
                height: 104,
                borderRadius: BorderRadius.circular(12),
              ),
              const SizedBox(width: 12),
              Expanded(
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                item.title,
                                maxLines: 2,
                                overflow: TextOverflow.ellipsis,
                                style: AppTextStyles.body(
                                  fontSize: 15,
                                  fontWeight: FontWeight.w600,
                                ),
                              ),
                              if (item.tailorBusinessName != null)
                                Text(
                                  item.tailorBusinessName!,
                                  style: AppTextStyles.body(
                                    fontSize: 12.5,
                                    color: mutedColor,
                                  ),
                                ),
                            ],
                          ),
                        ),
                        IconButton(
                          key: Key('wishlist_remove_${item.designId}'),
                          tooltip: 'Remove from wishlist',
                          onPressed: onRemove,
                          icon: Icon(Icons.close, size: 20, color: mutedColor),
                        ),
                      ],
                    ),
                    if (amount != null) ...[
                      const SizedBox(height: 4),
                      Text(
                        item.amountToPayMinor != null
                            ? '${CurrencyFormatter.formatNaira(amount)} in total'
                            : CurrencyFormatter.formatNaira(amount),
                        style: AppTextStyles.body(
                          fontSize: 14,
                          fontWeight: FontWeight.w600,
                          color: isDark ? AppColors.champagne : AppColors.gold,
                        ),
                      ),
                    ],
                    const SizedBox(height: 6),
                    Text(
                      _statusText,
                      style: AppTextStyles.body(
                        fontSize: 12.5,
                        color: mutedColor,
                      ),
                    ),
                    if (item.status == WishlistItemStatus.needsDetails)
                      _CardAction(
                        actionKey: Key('wishlist_details_${item.designId}'),
                        label: 'Add details',
                        onPressed: onAddDetails,
                      )
                    else if (item.status == WishlistItemStatus.gifted) ...[
                      Wrap(
                        spacing: 12,
                        children: [
                          _CardAction(
                            actionKey: item.orderId == null
                                ? Key('wishlist_details_${item.designId}')
                                : Key('wishlist_order_${item.designId}'),
                            label: item.orderId == null
                                ? 'Add details & claim gift'
                                : 'View order',
                            onPressed: item.orderId == null
                                ? onAddDetails
                                : onOpenOrder,
                          ),
                          if (onReturnGift != null)
                            _CardAction(
                              actionKey:
                                  Key('wishlist_return_gift_${item.designId}'),
                              label: 'Return gift',
                              onPressed: onReturnGift!,
                            ),
                        ],
                      ),
                    ] else if (item.orderId != null)
                      _CardAction(
                        actionKey: Key('wishlist_order_${item.designId}'),
                        label: 'View order',
                        onPressed: onOpenOrder,
                      ),
                  ],
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class _CardAction extends StatelessWidget {
  final Key actionKey;
  final String label;
  final VoidCallback onPressed;

  const _CardAction({
    required this.actionKey,
    required this.label,
    required this.onPressed,
  });

  @override
  Widget build(BuildContext context) {
    final isDark = Theme.of(context).brightness == Brightness.dark;
    return TextButton(
      key: actionKey,
      onPressed: onPressed,
      style: TextButton.styleFrom(
        foregroundColor: isDark ? AppColors.champagne : AppColors.oxblood,
        padding: EdgeInsets.zero,
        alignment: Alignment.centerLeft,
      ),
      child: Text(label),
    );
  }
}
