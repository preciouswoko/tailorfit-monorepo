import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../vouchers/domain/entities/voucher_entities.dart';
import '../../../vouchers/presentation/state/voucher_providers.dart';
import '../../../vouchers/presentation/widgets/voucher_card.dart';
import '../../../vouchers/presentation/widgets/voucher_code_field.dart';
import '../state/checkout_providers.dart';

/// Lets the customer put one discount code on the order. The price summary
/// below it shows what the code takes off.
class CheckoutVoucherSection extends ConsumerStatefulWidget {
  final CheckoutState state;
  final CheckoutController controller;
  final String? tailorId;

  const CheckoutVoucherSection({
    super.key,
    required this.state,
    required this.controller,
    this.tailorId,
  });

  @override
  ConsumerState<CheckoutVoucherSection> createState() =>
      _CheckoutVoucherSectionState();
}

class _CheckoutVoucherSectionState
    extends ConsumerState<CheckoutVoucherSection> {
  final _codeController = TextEditingController();

  @override
  void dispose() {
    _codeController.dispose();
    super.dispose();
  }

  void _apply(String code) {
    FocusScope.of(context).unfocus();
    _codeController.text = VoucherRules.normalizeCode(code);
    widget.controller.applyVoucher(code);
  }

  @override
  Widget build(BuildContext context) {
    final state = widget.state;
    // Offers are a convenience: a code can still be typed if they don't load.
    final offers =
        ref.watch(myVouchersProvider(widget.tailorId)).valueOrNull ?? const [];
    final usable = offers
        .where((v) => v.terms.worksOnPrice(state.basePriceMinor))
        .toList();

    return Card(
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text('Voucher', style: AppTextStyles.heading(fontSize: 18)),
            const SizedBox(height: 10),
            if (state.voucherCode != null)
              _AppliedVoucher(
                state: state,
                onRemove: () {
                  _codeController.clear();
                  widget.controller.removeVoucher();
                },
              )
            else ...[
              VoucherCodeField(
                controller: _codeController,
                buttonLabel: 'Apply',
                errorText: state.voucherError,
                onSubmit: _apply,
                onChanged: widget.controller.clearVoucherError,
              ),
              for (final voucher in usable) ...[
                const SizedBox(height: 10),
                _VoucherOffer(
                  voucher: voucher,
                  onUse: () => _apply(voucher.terms.code),
                ),
              ],
            ],
          ],
        ),
      ),
    );
  }
}

class _AppliedVoucher extends StatelessWidget {
  final CheckoutState state;
  final VoidCallback onRemove;

  const _AppliedVoucher({required this.state, required this.onRemove});

  @override
  Widget build(BuildContext context) {
    final quote = state.quote;
    final isQuoted = quote?.voucherCode == state.voucherCode;
    final status = isQuoted
        ? '${CurrencyFormatter.formatNaira(quote!.discountMinor)} off this order'
        : state.isLoadingQuote
            ? 'Checking your voucher...'
            : 'You will see the discount once your address is filled in.';
    return Row(
      children: [
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              VoucherCodeChip(code: state.voucherCode!),
              const SizedBox(height: 6),
              Text(
                status,
                key: const Key('voucher_status'),
                style: AppTextStyles.body(
                  fontSize: 13,
                  color: isQuoted ? AppColors.success : AppColors.muted,
                ),
              ),
            ],
          ),
        ),
        TextButton(
          key: const Key('remove_voucher_button'),
          onPressed: onRemove,
          child: const Text('Remove'),
        ),
      ],
    );
  }
}

class _VoucherOffer extends StatelessWidget {
  final CustomerVoucher voucher;
  final VoidCallback onUse;

  const _VoucherOffer({required this.voucher, required this.onUse});

  @override
  Widget build(BuildContext context) {
    return Row(
      children: [
        const Icon(
          Icons.confirmation_number_outlined,
          size: 20,
          color: AppColors.gold,
        ),
        const SizedBox(width: 10),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                voucher.terms.valueLabel,
                style: AppTextStyles.label(fontSize: 13.5),
              ),
              Text(
                voucher.terms.description,
                maxLines: 2,
                overflow: TextOverflow.ellipsis,
                style: AppTextStyles.body(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              ),
            ],
          ),
        ),
        TextButton(
          key: Key('use_voucher_${voucher.terms.code}'),
          onPressed: onUse,
          child: const Text('Use'),
        ),
      ],
    );
  }
}
