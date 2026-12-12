import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/earnings_entities.dart';
import '../state/earnings_providers.dart';

/// Shared form for setting or changing a Tailor or Rider payout bank account.
class PayoutAccountFormPage extends ConsumerStatefulWidget {
  const PayoutAccountFormPage({super.key});

  @override
  ConsumerState<PayoutAccountFormPage> createState() =>
      _PayoutAccountFormPageState();
}

class _PayoutAccountFormPageState extends ConsumerState<PayoutAccountFormPage> {
  final _formKey = GlobalKey<FormState>();
  final _accountNumberCtrl = TextEditingController();
  PayoutBank? _selectedBank;
  bool _saving = false;
  String? _submitError;

  static final RegExp _nubanRegex = RegExp(r'^[0-9]{10}$');

  @override
  void dispose() {
    _accountNumberCtrl.dispose();
    super.dispose();
  }

  Future<void> _pickBank(List<PayoutBank> banks) async {
    final chosen = await showModalBottomSheet<PayoutBank>(
      context: context,
      isScrollControlled: true,
      builder: (ctx) => _BankSearchSheet(banks: banks),
    );
    if (chosen != null && mounted) {
      setState(() {
        _selectedBank = chosen;
        _submitError = null;
      });
    }
  }

  Future<void> _submit() async {
    setState(() => _submitError = null);
    if (_selectedBank == null) {
      setState(() => _submitError = 'Please select your bank.');
      return;
    }
    if (!_formKey.currentState!.validate()) return;

    setState(() => _saving = true);
    try {
      final locationHeader = await ref.read(passiveLocationReaderProvider)();
      await ref.read(earningsRepositoryProvider).savePayoutAccount(
            bankCode: _selectedBank!.code,
            accountNumber: _accountNumberCtrl.text.trim(),
            locationHeader: locationHeader,
          );
      if (!mounted) return;
      ref.invalidate(payoutAccountProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Payout bank account saved.')),
      );
      Navigator.of(context).pop(true);
    } on ForbiddenFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _saving = false;
        _submitError = failure.message;
      });
    } on ValidationFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _saving = false;
        _submitError = failure.message;
      });
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _submitError = failure.message;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _submitError = 'Could not save your payout account. Please try again.';
      });
    } finally {
      if (mounted) {
        setState(() => _saving = false);
      }
    }
  }

  @override
  Widget build(BuildContext context) {
    final banksAsync = ref.watch(payoutBanksProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Payout bank account')),
      body: LoadingOverlay(
        isLoading: _saving,
        message: 'Verifying bank account...',
        child: banksAsync.when(
          loading: () => const RingTLoadingView(message: 'Loading banks...'),
          error: (error, _) => ErrorStateView(
            error: error,
            onRetry: () => ref.invalidate(payoutBanksProvider),
          ),
          data: (banks) => SingleChildScrollView(
            padding: const EdgeInsets.all(20),
            child: Form(
              key: _formKey,
              child: Column(
                crossAxisAlignment: CrossAxisAlignment.stretch,
                children: [
                  Container(
                    key: const Key('payout_cooling_off_notice'),
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: AppColors.champagne.withValues(alpha: 0.24),
                      borderRadius: BorderRadius.circular(14),
                      border: Border.all(
                        color: AppColors.gold.withValues(alpha: 0.55),
                      ),
                    ),
                    child: Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        const Icon(
                          Icons.shield_outlined,
                          color: AppColors.oxblood,
                          size: 20,
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: Text(
                            "For your safety we'll email you, and payouts wait 24 hours before going to a new account.",
                            style: AppTextStyles.body(fontSize: 13),
                          ),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 20),
                  InkWell(
                    key: const Key('select_bank_field'),
                    borderRadius: BorderRadius.circular(12),
                    onTap: _saving ? null : () => _pickBank(banks),
                    child: InputDecorator(
                      decoration: const InputDecoration(
                        labelText: 'Bank',
                        suffixIcon: Icon(Icons.search),
                      ),
                      child: Text(
                        _selectedBank?.name ?? 'Tap to search banks',
                        style: AppTextStyles.body(
                          color: _selectedBank == null
                              ? AppColors.muted
                              : AppColors.ink,
                        ),
                      ),
                    ),
                  ),
                  const SizedBox(height: 16),
                  TextFormField(
                    key: const Key('account_number_field'),
                    controller: _accountNumberCtrl,
                    keyboardType: TextInputType.number,
                    maxLength: 10,
                    inputFormatters: [FilteringTextInputFormatter.digitsOnly],
                    decoration: const InputDecoration(
                      labelText: 'Account number (10-digit NUBAN)',
                      hintText: '0123456789',
                    ),
                    validator: (raw) {
                      final v = (raw ?? '').trim();
                      if (!_nubanRegex.hasMatch(v)) {
                        return 'Enter a valid 10-digit account number.';
                      }
                      return null;
                    },
                  ),
                  if (_submitError != null) ...[
                    const SizedBox(height: 12),
                    Text(
                      _submitError!,
                      key: const Key('payout_account_error'),
                      style: AppTextStyles.body(
                        color: AppColors.error,
                        fontSize: 13,
                      ),
                    ),
                  ],
                  const SizedBox(height: 20),
                  FilledButton(
                    key: const Key('save_payout_account_button'),
                    style: FilledButton.styleFrom(
                      backgroundColor: AppColors.oxblood,
                      foregroundColor: AppColors.ivory,
                      padding: const EdgeInsets.symmetric(vertical: 15),
                    ),
                    onPressed: _saving ? null : _submit,
                    child: const Text('Save payout account'),
                  ),
                ],
              ),
            ),
          ),
        ),
      ),
    );
  }
}

class _BankSearchSheet extends StatefulWidget {
  final List<PayoutBank> banks;

  const _BankSearchSheet({required this.banks});

  @override
  State<_BankSearchSheet> createState() => _BankSearchSheetState();
}

class _BankSearchSheetState extends State<_BankSearchSheet> {
  String _query = '';

  @override
  Widget build(BuildContext context) {
    final q = _query.trim().toLowerCase();
    final filtered = q.isEmpty
        ? widget.banks
        : widget.banks.where((b) => b.name.toLowerCase().contains(q)).toList();

    return SafeArea(
      child: SizedBox(
        height: MediaQuery.of(context).size.height * 0.72,
        child: Column(
          children: [
            Padding(
              padding: const EdgeInsets.fromLTRB(16, 16, 16, 8),
              child: TextField(
                key: const Key('bank_search_input'),
                autofocus: true,
                decoration: const InputDecoration(
                  prefixIcon: Icon(Icons.search),
                  hintText: 'Search bank name',
                ),
                onChanged: (v) => setState(() => _query = v),
              ),
            ),
            Expanded(
              child: filtered.isEmpty
                  ? const EmptyStateView(
                      icon: Icons.account_balance_outlined,
                      title: 'No matching banks',
                      message: 'Try a different bank name.',
                    )
                  : ListView.separated(
                      itemCount: filtered.length,
                      separatorBuilder: (_, __) => const Divider(height: 1),
                      itemBuilder: (context, index) {
                        final bank = filtered[index];
                        return ListTile(
                          title: Text(bank.name),
                          onTap: () => Navigator.of(context).pop(bank),
                        );
                      },
                    ),
            ),
          ],
        ),
      ),
    );
  }
}
