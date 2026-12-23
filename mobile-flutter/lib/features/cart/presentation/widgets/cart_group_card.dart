import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/lazy_network_image.dart';
import '../../domain/entities/cart_entities.dart';
import 'cart_checkout_button.dart';

/// One tailor's designs in the cart, with their own total and checkout.
class CartGroupCard extends StatelessWidget {
  final CartGroup group;
  final ValueChanged<CartLine> onRemoveLine;
  final VoidCallback onRemoveGroup;

  const CartGroupCard({
    super.key,
    required this.group,
    required this.onRemoveLine,
    required this.onRemoveGroup,
  });

  @override
  Widget build(BuildContext context) {
    final orderable = group.availableLines.length;

    return Card(
      margin: EdgeInsets.zero,
      clipBehavior: Clip.antiAlias,
      child: Column(
        crossAxisAlignment: CrossAxisAlignment.stretch,
        children: [
          _GroupHeader(group: group, onRemove: onRemoveGroup),
          Divider(height: 1, color: Theme.of(context).colorScheme.outline),
          for (final line in group.lines)
            _CartLineTile(line: line, onRemove: () => onRemoveLine(line)),
          Divider(height: 1, color: Theme.of(context).colorScheme.outline),
          Padding(
            padding: const EdgeInsets.all(16),
            child: Column(
              children: [
                Row(
                  children: [
                    Expanded(
                      child: Text(
                        orderable == 1 ? '1 design' : '$orderable designs',
                        style: AppTextStyles.body(
                            color: AppColors.mutedOn(
                                Theme.of(context).brightness)),
                      ),
                    ),
                    Text(
                      CurrencyFormatter.formatNaira(group.totalMinor),
                      key: Key('cart_total_${group.tailorId}'),
                      style: AppTextStyles.heading(fontSize: 18),
                    ),
                  ],
                ),
                const SizedBox(height: 12),
                CartCheckoutButton(
                  key: Key('cart_checkout_${group.tailorId}'),
                  line: group.nextLine,
                  label: _checkoutLabel(orderable),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }

  static String _checkoutLabel(int orderable) => switch (orderable) {
        0 => 'Currently unavailable',
        1 => 'Checkout',
        _ => 'Checkout, one design at a time',
      };
}

class _GroupHeader extends StatelessWidget {
  final CartGroup group;
  final VoidCallback onRemove;

  const _GroupHeader({required this.group, required this.onRemove});

  @override
  Widget build(BuildContext context) {
    return ListTile(
      leading: const CircleAvatar(
        backgroundColor: AppColors.oxblood,
        child: Icon(
          Icons.storefront_outlined,
          color: AppColors.champagne,
          size: 20,
        ),
      ),
      title: Text(
        group.tailorBusinessName,
        maxLines: 1,
        overflow: TextOverflow.ellipsis,
        style: AppTextStyles.heading(fontSize: 17),
      ),
      trailing: IconButton(
        key: Key('cart_remove_group_${group.tailorId}'),
        tooltip: 'Remove everything from ${group.tailorBusinessName}',
        icon: Icon(Icons.delete_outline,
            color: AppColors.mutedOn(Theme.of(context).brightness)),
        onPressed: onRemove,
      ),
      onTap: () => context.push('/customer/tailors/${group.tailorId}'),
    );
  }
}

class _CartLineTile extends StatelessWidget {
  final CartLine line;
  final VoidCallback onRemove;

  const _CartLineTile({required this.line, required this.onRemove});

  void _openDesign(BuildContext context) {
    final designIdeaId = line.item.designIdeaId;
    context.push(
      Uri(
        path: '/customer/designs/${line.item.designId}',
        queryParameters:
            designIdeaId == null ? null : {'designIdeaId': designIdeaId},
      ).toString(),
    );
  }

  @override
  Widget build(BuildContext context) {
    return InkWell(
      key: Key('cart_line_${line.item.designId}'),
      onTap: line.isRemoved ? null : () => _openDesign(context),
      child: Padding(
        padding: const EdgeInsets.fromLTRB(16, 10, 4, 10),
        child: Row(
          children: [
            ClipRRect(
              borderRadius: BorderRadius.circular(12),
              child: LazyNetworkImage(
                url: line.photoUrl,
                width: 56,
                height: 56,
              ),
            ),
            const SizedBox(width: 12),
            Expanded(
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.start,
                children: [
                  Text(
                    line.title,
                    maxLines: 2,
                    overflow: TextOverflow.ellipsis,
                    style: AppTextStyles.label(fontSize: 14.5),
                  ),
                  const SizedBox(height: 2),
                  Text(
                    CurrencyFormatter.formatNaira(line.priceMinor),
                    style: AppTextStyles.body(
                        color: AppColors.mutedOn(Theme.of(context).brightness)),
                  ),
                  if (_notice case final notice?)
                    Text(
                      notice,
                      style: AppTextStyles.body(
                        fontSize: 12,
                        color:
                            line.isAvailable ? AppColors.gold : AppColors.error,
                        fontWeight: FontWeight.w500,
                      ),
                    ),
                ],
              ),
            ),
            IconButton(
              key: Key('cart_remove_${line.item.designId}'),
              tooltip: 'Remove ${line.title}',
              icon: Icon(Icons.close,
                  size: 20,
                  color: AppColors.mutedOn(Theme.of(context).brightness)),
              onPressed: onRemove,
            ),
          ],
        ),
      ),
    );
  }

  String? get _notice {
    if (line.isRemoved) return 'No longer offered by this tailor';
    if (!line.isAvailable) return 'Unavailable right now';
    if (line.hasPriceChanged) {
      return 'Was ${CurrencyFormatter.formatNaira(line.item.priceMinor)} '
          'when you added it';
    }
    return null;
  }
}
