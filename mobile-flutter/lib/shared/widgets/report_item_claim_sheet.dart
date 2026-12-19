import 'package:flutter/material.dart';
import 'package:go_router/go_router.dart';

import '../../core/errors/app_failure.dart';
import '../../features/tailor_orders/domain/entities/tailor_order_entities.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';
import 'tailorfit_button.dart';

/// Shared form for filing a lost or damaged fabric/garment claim
/// (`POST /api/orders/{orderId}/claims`) across Customer, Tailor, and Rider.
Future<OrderClaimResult?> showReportItemClaimSheet(
  BuildContext context, {
  required Future<OrderClaimResult> Function(OrderClaimRequest request)
      onSubmit,
  VoidCallback? onOpenSupport,
}) {
  return showModalBottomSheet<OrderClaimResult>(
    context: context,
    isScrollControlled: true,
    backgroundColor: AppColors.card,
    shape: const RoundedRectangleBorder(
      borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
    ),
    builder: (ctx) => _ReportItemClaimSheet(
      onSubmit: onSubmit,
      onOpenSupport: onOpenSupport,
    ),
  );
}

class _ReportItemClaimSheet extends StatefulWidget {
  final Future<OrderClaimResult> Function(OrderClaimRequest request) onSubmit;
  final VoidCallback? onOpenSupport;

  const _ReportItemClaimSheet({
    required this.onSubmit,
    this.onOpenSupport,
  });

  @override
  State<_ReportItemClaimSheet> createState() => _ReportItemClaimSheetState();
}

class _ReportItemClaimSheetState extends State<_ReportItemClaimSheet> {
  static const int _maxDescriptionLength = 2000;

  final TextEditingController _descriptionCtrl = TextEditingController();
  OrderClaimItem _item = OrderClaimItem.garment;
  OrderClaimProblem _problem = OrderClaimProblem.damaged;
  bool _submitting = false;
  String? _errorText;
  OrderClaimResult? _result;

  @override
  void dispose() {
    _descriptionCtrl.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final description = _descriptionCtrl.text.trim();
    if (description.isEmpty) {
      setState(() {
        _errorText = 'Please describe what happened and when.';
      });
      return;
    }
    if (description.length > _maxDescriptionLength) {
      setState(() {
        _errorText =
            'Description must be $_maxDescriptionLength characters or fewer.';
      });
      return;
    }

    setState(() {
      _submitting = true;
      _errorText = null;
    });
    try {
      final result = await widget.onSubmit(
        OrderClaimRequest(
          item: _item,
          problem: _problem,
          description: description,
        ),
      );
      if (!mounted) return;
      setState(() {
        _result = result;
        _submitting = false;
      });
    } on AppFailure catch (failure) {
      if (!mounted) return;
      setState(() {
        _errorText = failure.message;
        _submitting = false;
      });
    } catch (_) {
      if (!mounted) return;
      setState(() {
        _errorText = 'Could not submit your claim. Please try again.';
        _submitting = false;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    final bottomInset = MediaQuery.of(context).viewInsets.bottom;
    final result = _result;

    return Padding(
      padding: EdgeInsets.fromLTRB(20, 16, 20, 20 + bottomInset),
      child: SingleChildScrollView(
        child: result != null
            ? _buildConfirmation(context, result)
            : _buildForm(context),
      ),
    );
  }

  Widget _buildConfirmation(BuildContext context, OrderClaimResult result) {
    return Column(
      key: const Key('claim_submitted_confirmation'),
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Center(
          child: Container(
            width: 40,
            height: 4,
            decoration: BoxDecoration(
              color: AppColors.border,
              borderRadius: BorderRadius.circular(2),
            ),
          ),
        ),
        const SizedBox(height: 16),
        Row(
          children: [
            const Icon(
              Icons.check_circle_outline,
              color: AppColors.oxblood,
              size: 26,
            ),
            const SizedBox(width: 10),
            Expanded(
              child: Text(
                'Ticket opened, order on hold',
                style: AppTextStyles.heading(fontSize: 20),
              ),
            ),
          ],
        ),
        const SizedBox(height: 8),
        Text(
          'Support ticket ${result.ticketId} has been opened and the order is paused while our team investigates.',
          style: AppTextStyles.body(fontSize: 13.5, color: AppColors.muted),
        ),
        const SizedBox(height: 16),
        TailorFitPrimaryButton(
          key: const Key('claim_open_support_button'),
          label: 'View support ticket',
          onPressed: () {
            Navigator.of(context).pop(result);
            if (widget.onOpenSupport != null) {
              widget.onOpenSupport!();
            } else {
              context.push('/support');
            }
          },
        ),
        const SizedBox(height: 8),
        TextButton(
          key: const Key('claim_done_button'),
          onPressed: () => Navigator.of(context).pop(result),
          child: const Text('Done'),
        ),
      ],
    );
  }

  Widget _buildForm(BuildContext context) {
    return Column(
      key: const Key('report_item_claim_sheet'),
      mainAxisSize: MainAxisSize.min,
      crossAxisAlignment: CrossAxisAlignment.stretch,
      children: [
        Center(
          child: Container(
            width: 40,
            height: 4,
            decoration: BoxDecoration(
              color: AppColors.border,
              borderRadius: BorderRadius.circular(2),
            ),
          ),
        ),
        const SizedBox(height: 14),
        Text(
          'Report lost or damaged item',
          style: AppTextStyles.heading(fontSize: 21),
        ),
        const SizedBox(height: 6),
        Text(
          'This opens a support ticket and puts the order on hold while our team checks handovers and photos.',
          style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
        ),
        const SizedBox(height: 16),
        Text('Item', style: AppTextStyles.label(fontSize: 13.5)),
        const SizedBox(height: 8),
        Wrap(
          spacing: 8,
          children: [
            for (final option in OrderClaimItem.values)
              ChoiceChip(
                key: Key('claim_item_${option.apiValue}'),
                label: Text(option.label),
                selected: _item == option,
                selectedColor: AppColors.oxblood,
                backgroundColor: AppColors.ivory,
                labelStyle: AppTextStyles.label(
                  fontSize: 13,
                  color: _item == option ? AppColors.champagne : AppColors.ink,
                ),
                onSelected: _submitting
                    ? null
                    : (_) => setState(() => _item = option),
              ),
          ],
        ),
        const SizedBox(height: 14),
        Text('Problem', style: AppTextStyles.label(fontSize: 13.5)),
        const SizedBox(height: 8),
        Wrap(
          spacing: 8,
          children: [
            for (final option in OrderClaimProblem.values)
              ChoiceChip(
                key: Key('claim_problem_${option.apiValue}'),
                label: Text(option.label),
                selected: _problem == option,
                selectedColor: AppColors.oxblood,
                backgroundColor: AppColors.ivory,
                labelStyle: AppTextStyles.label(
                  fontSize: 13,
                  color:
                      _problem == option ? AppColors.champagne : AppColors.ink,
                ),
                onSelected: _submitting
                    ? null
                    : (_) => setState(() => _problem = option),
              ),
          ],
        ),
        const SizedBox(height: 14),
        TextField(
          key: const Key('claim_description_field'),
          controller: _descriptionCtrl,
          maxLines: 4,
          maxLength: _maxDescriptionLength,
          enabled: !_submitting,
          decoration: InputDecoration(
            labelText: 'What happened?',
            hintText: 'Describe what happened and when.',
            errorText: _errorText,
          ),
          onChanged: (_) {
            if (_errorText != null) {
              setState(() => _errorText = null);
            }
          },
        ),
        const SizedBox(height: 14),
        Row(
          children: [
            Expanded(
              child: OutlinedButton(
                onPressed: _submitting ? null : () => Navigator.of(context).pop(),
                child: const Text('Cancel'),
              ),
            ),
            const SizedBox(width: 10),
            Expanded(
              flex: 2,
              child: TailorFitPrimaryButton(
                key: const Key('submit_claim_button'),
                label: 'Submit claim',
                isLoading: _submitting,
                onPressed: _submitting ? null : _submit,
              ),
            ),
          ],
        ),
      ],
    );
  }
}
