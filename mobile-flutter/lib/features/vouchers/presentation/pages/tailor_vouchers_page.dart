import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/currency_formatter.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/voucher_entities.dart';
import '../state/voucher_providers.dart';
import '../widgets/voucher_card.dart';

/// The tailor's own discount codes: see how they do, share, add and stop them.
class TailorVouchersPage extends ConsumerWidget {
  const TailorVouchersPage({super.key});

  Future<void> _create(BuildContext context, WidgetRef ref) async {
    final code = await context.push<String>('/tailor/vouchers/new');
    if (code == null || !context.mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text('$code is ready to use.')),
    );
    await ref.read(tailorVouchersControllerProvider.notifier).refresh();
  }

  Future<void> _copy(BuildContext context, String code) async {
    await Clipboard.setData(ClipboardData(text: code));
    if (!context.mounted) return;
    ScaffoldMessenger.of(context).showSnackBar(
      SnackBar(content: Text('$code copied. Send it to your customers.')),
    );
  }

  Future<void> _stop(BuildContext context, WidgetRef ref, String code,
      String voucherId) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (dialogContext) => AlertDialog(
        title: Text('Stop $code?', style: AppTextStyles.heading(fontSize: 20)),
        content: const Text(
          'Customers can no longer use it, and it can\'t be started again. Orders already placed keep their discount.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(dialogContext).pop(false),
            child: const Text('Keep it'),
          ),
          TextButton(
            key: const Key('confirm_stop_voucher'),
            style: TextButton.styleFrom(foregroundColor: AppColors.error),
            onPressed: () => Navigator.of(dialogContext).pop(true),
            child: const Text('Stop code'),
          ),
        ],
      ),
    );
    if (confirmed != true || !context.mounted) return;
    try {
      await ref.read(tailorVouchersControllerProvider.notifier).stop(voucherId);
    } on AppFailure catch (failure) {
      if (!context.mounted) return;
      ScaffoldMessenger.of(context)
          .showSnackBar(SnackBar(content: Text(failure.message)));
    }
  }

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final state = ref.watch(tailorVouchersControllerProvider);
    final controller = ref.read(tailorVouchersControllerProvider.notifier);

    return Scaffold(
      appBar: AppBar(title: const Text('Discount codes')),
      body: state.isLoading && state.items.isEmpty
          ? const RingTLoadingView(message: 'Loading your codes...')
          : state.error != null
              ? ErrorStateView(error: state.error!, onRetry: controller.refresh)
              : RefreshIndicator(
                  color: AppColors.oxblood,
                  onRefresh: controller.refresh,
                  child: ListView(
                    padding: const EdgeInsets.fromLTRB(16, 16, 16, 28),
                    children: state.items.isEmpty
                        ? [
                            EmptyStateView(
                              icon: Icons.confirmation_number_outlined,
                              title: 'No discount codes yet',
                              message:
                                  'Give your customers a code to use on orders with you. The discount comes out of your share of the order.',
                              actionLabel: 'Create a code',
                              onAction: () => _create(context, ref),
                            ),
                          ]
                        : [
                            TailorFitPrimaryButton(
                              key: const Key('create_voucher_button'),
                              label: 'Create a code',
                              onPressed: () => _create(context, ref),
                            ),
                            const SizedBox(height: 16),
                            for (final voucher in state.items) ...[
                              _TailorVoucherCard(
                                voucher: voucher,
                                onCopy: () =>
                                    _copy(context, voucher.terms.code),
                                onStop: () => _stop(
                                  context,
                                  ref,
                                  voucher.terms.code,
                                  voucher.terms.voucherId,
                                ),
                              ),
                              const SizedBox(height: 12),
                            ],
                            if (state.isLoadingMore)
                              const RingTLoadingView(message: 'Loading more...')
                            else if (state.hasMore)
                              TailorFitOutlinedButton(
                                label: 'Show more',
                                onPressed: controller.loadMore,
                              ),
                          ],
                  ),
                ),
    );
  }
}

class _TailorVoucherCard extends StatelessWidget {
  final TailorVoucher voucher;
  final VoidCallback onCopy;
  final VoidCallback onStop;

  const _TailorVoucherCard({
    required this.voucher,
    required this.onCopy,
    required this.onStop,
  });

  @override
  Widget build(BuildContext context) {
    final isActive = voucher.state == TailorVoucherState.active;
    final used = voucher.maxUses == null
        ? 'Used ${voucher.uses} times'
        : 'Used ${voucher.uses} of ${voucher.maxUses} times';
    return VoucherCard(
      key: Key('tailor_voucher_${voucher.terms.code}'),
      terms: voucher.terms,
      details: [
        used,
        if (voucher.discountGivenMinor > 0)
          '${CurrencyFormatter.formatNaira(voucher.discountGivenMinor)} given so far',
        voucher.listed
            ? 'Shown to your customers at checkout'
            : 'Only for people you give it to',
      ],
      badge: Text(
        voucher.state.label,
        style: AppTextStyles.label(
          fontSize: 12.5,
          color: isActive ? AppColors.success : AppColors.muted,
        ),
      ),
      action: isActive
          ? Row(
              mainAxisSize: MainAxisSize.min,
              children: [
                IconButton(
                  tooltip: 'Copy code',
                  icon: const Icon(Icons.copy_rounded, size: 20),
                  onPressed: onCopy,
                ),
                IconButton(
                  key: Key('stop_voucher_${voucher.terms.code}'),
                  tooltip: 'Stop code',
                  color: AppColors.error,
                  icon: const Icon(Icons.block_rounded, size: 20),
                  onPressed: onStop,
                ),
              ],
            )
          : null,
    );
  }
}
