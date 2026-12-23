import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/voucher_entities.dart';
import '../state/voucher_providers.dart';
import '../widgets/voucher_card.dart';
import '../widgets/voucher_code_field.dart';

/// The customer's discount codes, reached from Home. They are used at checkout.
class CustomerVouchersPage extends ConsumerStatefulWidget {
  const CustomerVouchersPage({super.key});

  @override
  ConsumerState<CustomerVouchersPage> createState() =>
      _CustomerVouchersPageState();
}

class _CustomerVouchersPageState extends ConsumerState<CustomerVouchersPage> {
  final _codeController = TextEditingController();
  bool _saving = false;
  String? _codeError;

  @override
  void dispose() {
    _codeController.dispose();
    super.dispose();
  }

  Future<void> _save(String code) async {
    final problem = VoucherRules.codeProblem(code);
    if (problem != null) {
      setState(() => _codeError = problem);
      return;
    }
    setState(() {
      _saving = true;
      _codeError = null;
    });
    try {
      final voucher = await ref.read(vouchersRepositoryProvider).saveCode(code);
      if (!mounted) return;
      _codeController.clear();
      FocusScope.of(context).unfocus();
      ref.invalidate(myVouchersProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(
          content: Text('${voucher.terms.code} added. Use it at checkout.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (mounted) setState(() => _codeError = failure.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final vouchers = ref.watch(myVouchersProvider(null));
    return Scaffold(
      appBar: AppBar(title: const Text('Vouchers')),
      body: RefreshIndicator(
        color: AppColors.oxblood,
        onRefresh: () => ref.refresh(myVouchersProvider(null).future),
        child: ListView(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 28),
          children: [
            Text(
              'Got a code from TailorFit or your tailor? Add it here.',
              style: AppTextStyles.body(fontSize: 14, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            VoucherCodeField(
              controller: _codeController,
              buttonLabel: 'Add',
              errorText: _codeError,
              isBusy: _saving,
              onSubmit: _save,
              onChanged: () {
                if (_codeError != null) setState(() => _codeError = null);
              },
            ),
            const SizedBox(height: 20),
            ...vouchers.when(
              loading: () => const [
                RingTLoadingView(message: 'Loading your vouchers...'),
              ],
              error: (error, _) => [
                ErrorStateView(
                  error: error,
                  onRetry: () => ref.invalidate(myVouchersProvider(null)),
                ),
              ],
              data: (items) => items.isEmpty
                  ? const [
                      EmptyStateView(
                        icon: Icons.confirmation_number_outlined,
                        title: 'No vouchers yet',
                        message:
                            'Discounts from TailorFit and codes you add show up here.',
                      ),
                    ]
                  : [
                      for (final voucher in items) ...[
                        VoucherCard(
                          key: Key('voucher_${voucher.terms.code}'),
                          terms: voucher.terms,
                          details: [
                            voucher.giverLabel,
                            if (voucher.usesLeft > 1)
                              '${voucher.usesLeft} uses left',
                          ],
                        ),
                        const SizedBox(height: 12),
                      ],
                      Text(
                        'Choose a voucher when you place an order, one per order. On smaller orders a TailorFit voucher can take off less than shown here. Checkout always shows the exact discount before you order.',
                        style: AppTextStyles.body(
                          fontSize: 12.5,
                          color: AppColors.muted,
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
