import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../domain/entities/voucher_entities.dart';
import '../state/voucher_providers.dart';
import '../widgets/voucher_card.dart';

/// Form for a tailor's new discount code. Pops with the code once it is saved.
class CreateTailorVoucherPage extends ConsumerStatefulWidget {
  const CreateTailorVoucherPage({super.key});

  @override
  ConsumerState<CreateTailorVoucherPage> createState() =>
      _CreateTailorVoucherPageState();
}

class _CreateTailorVoucherPageState
    extends ConsumerState<CreateTailorVoucherPage> {
  final _formKey = GlobalKey<FormState>();
  final _code = TextEditingController();
  final _description = TextEditingController();
  final _value = TextEditingController();
  final _maxDiscount = TextEditingController();
  final _minOrder = TextEditingController();
  final _maxUses = TextEditingController();
  final _perCustomer = TextEditingController(text: '1');

  VoucherKind _kind = VoucherKind.percent;
  DateTime? _lastDay;
  bool _listed = true;
  bool _saving = false;
  String? _error;

  bool get _isPercent => _kind == VoucherKind.percent;

  @override
  void dispose() {
    for (final controller in [
      _code,
      _description,
      _value,
      _maxDiscount,
      _minOrder,
      _maxUses,
      _perCustomer,
    ]) {
      controller.dispose();
    }
    super.dispose();
  }

  Future<void> _pickLastDay() async {
    final today = DateUtils.dateOnly(DateTime.now());
    final picked = await showDatePicker(
      context: context,
      initialDate: _lastDay ?? today.add(const Duration(days: 30)),
      firstDate: today,
      lastDate: today.add(const Duration(days: 730)),
      helpText: 'Last day customers can use it',
    );
    if (picked != null && mounted) setState(() => _lastDay = picked);
  }

  Future<void> _save() async {
    if (_saving || !_formKey.currentState!.validate()) return;
    setState(() {
      _saving = true;
      _error = null;
    });
    final lastDay = _lastDay;
    try {
      final voucher =
          await ref.read(vouchersRepositoryProvider).createTailorVoucher(
                CreateTailorVoucherInput(
                  code: _code.text,
                  description: _description.text,
                  kind: _kind,
                  percentBps: _isPercent
                      ? VoucherRules.parsePercent(_value.text)
                      : null,
                  amountMinor:
                      _isPercent ? null : VoucherRules.parseNaira(_value.text),
                  maxDiscountMinor: _isPercent
                      ? VoucherRules.parseNaira(_maxDiscount.text)
                      : null,
                  minOrderMinor: VoucherRules.parseNaira(_minOrder.text),
                  // The chosen day counts in full, in the tailor's own time.
                  expiresAt: lastDay == null
                      ? null
                      : DateTime(lastDay.year, lastDay.month, lastDay.day + 1)
                          .subtract(const Duration(seconds: 1)),
                  maxUses: VoucherRules.parseCount(_maxUses.text),
                  maxUsesPerCustomer:
                      VoucherRules.parseCount(_perCustomer.text) ?? 1,
                  listed: _listed,
                ),
              );
      if (mounted) Navigator.of(context).pop(voucher.terms.code);
    } on AppFailure catch (failure) {
      if (mounted) setState(() => _error = failure.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  static String? Function(String?) _optional(
    int? Function(String) parse,
    String problem,
  ) =>
      (raw) => raw == null || raw.trim().isEmpty || parse(raw) != null
          ? null
          : problem;

  @override
  Widget build(BuildContext context) {
    const money = TextInputType.numberWithOptions(decimal: true);
    const gap = SizedBox(height: 16);
    final lastDay = _lastDay;

    return Scaffold(
      appBar: AppBar(title: const Text('New discount code')),
      body: Form(
        key: _formKey,
        // Not a ListView: fields scrolled out of one are not validated.
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              Container(
                padding: const EdgeInsets.all(14),
                decoration: BoxDecoration(
                  color: AppColors.champagne.withValues(alpha: 0.25),
                  borderRadius: BorderRadius.circular(12),
                ),
                child: Text(
                  'You pay for this discount. It comes out of your share of each order that uses the code, and TailorFit\'s commission stays the same. It works only on orders with you.',
                  style: AppTextStyles.body(fontSize: 13.5),
                ),
              ),
              gap,
              TailorFitTextField(
                key: const Key('voucher_form_code'),
                controller: _code,
                label: 'Code',
                hint: 'ADA10',
                maxLength: VoucherRules.codeMaxLength,
                enabled: !_saving,
                validator: (raw) => VoucherRules.codeProblem(raw ?? ''),
              ),
              gap,
              TailorFitTextField(
                key: const Key('voucher_form_description'),
                controller: _description,
                label: 'What customers see',
                hint: '10% off for returning customers',
                maxLength: VoucherRules.descriptionMaxLength,
                enabled: !_saving,
                validator: (raw) => (raw ?? '').trim().isEmpty
                    ? 'Say what the discount is for.'
                    : null,
              ),
              gap,
              SegmentedButton<VoucherKind>(
                segments: const [
                  ButtonSegment(
                    value: VoucherKind.percent,
                    label: Text('Percentage'),
                  ),
                  ButtonSegment(
                    value: VoucherKind.amount,
                    label: Text('Fixed amount'),
                  ),
                ],
                selected: {_kind},
                onSelectionChanged: _saving
                    ? null
                    : (selection) => setState(() {
                          _kind = selection.first;
                          _value.clear();
                          _maxDiscount.clear();
                        }),
              ),
              gap,
              TailorFitTextField(
                key: const Key('voucher_form_value'),
                controller: _value,
                label: _isPercent ? 'Percentage off (%)' : 'Amount off (₦)',
                hint: _isPercent ? '10' : '5000',
                keyboardType: money,
                enabled: !_saving,
                validator: (raw) => _isPercent
                    ? (VoucherRules.parsePercent(raw ?? '') == null
                        ? 'Enter a percentage up to 100.'
                        : null)
                    : (VoucherRules.parseNaira(raw ?? '') == null
                        ? 'Enter an amount like 5000.'
                        : null),
              ),
              if (_isPercent) ...[
                gap,
                TailorFitTextField(
                  controller: _maxDiscount,
                  label: 'Most it takes off (₦, optional)',
                  keyboardType: money,
                  enabled: !_saving,
                  validator: _optional(
                    VoucherRules.parseNaira,
                    'Enter an amount like 5000.',
                  ),
                ),
              ],
              gap,
              TailorFitTextField(
                controller: _minOrder,
                label: 'Lowest design price it works on (₦, optional)',
                keyboardType: money,
                enabled: !_saving,
                validator: _optional(
                  VoucherRules.parseNaira,
                  'Enter an amount like 20000.',
                ),
              ),
              gap,
              TailorFitTextField(
                controller: _maxUses,
                label: 'Total uses (optional)',
                hint: 'No limit',
                keyboardType: TextInputType.number,
                enabled: !_saving,
                validator:
                    _optional(VoucherRules.parseCount, 'Enter a whole number.'),
              ),
              gap,
              TailorFitTextField(
                controller: _perCustomer,
                label: 'Uses per customer',
                keyboardType: TextInputType.number,
                textInputAction: TextInputAction.done,
                enabled: !_saving,
                validator: (raw) {
                  final count = VoucherRules.parseCount(raw ?? '');
                  return count == null ||
                          count > VoucherRules.usesPerCustomerMax
                      ? 'Enter 1 to ${VoucherRules.usesPerCustomerMax}.'
                      : null;
                },
              ),
              const SizedBox(height: 8),
              ListTile(
                contentPadding: EdgeInsets.zero,
                title: const Text('Last day'),
                subtitle: Text(
                  lastDay == null
                      ? 'No end date'
                      : VoucherCard.formatDate(lastDay),
                ),
                trailing: lastDay == null
                    ? const Icon(Icons.calendar_today_outlined)
                    : IconButton(
                        tooltip: 'Remove end date',
                        icon: const Icon(Icons.close_rounded),
                        onPressed: _saving
                            ? null
                            : () => setState(() => _lastDay = null),
                      ),
                onTap: _saving ? null : _pickLastDay,
              ),
              SwitchListTile(
                contentPadding: EdgeInsets.zero,
                value: _listed,
                title: const Text('Show it to customers at checkout'),
                subtitle: const Text(
                  'Turn this off to keep it for people you give the code to.',
                ),
                onChanged:
                    _saving ? null : (value) => setState(() => _listed = value),
              ),
              if (_error != null) ...[
                const SizedBox(height: 8),
                Text(
                  _error!,
                  key: const Key('voucher_form_error'),
                  style: AppTextStyles.body(color: AppColors.error),
                ),
              ],
              const SizedBox(height: 16),
              TailorFitPrimaryButton(
                key: const Key('voucher_form_save'),
                label: 'Create code',
                isLoading: _saving,
                onPressed: _save,
              ),
            ],
          ),
        ),
      ),
    );
  }
}
