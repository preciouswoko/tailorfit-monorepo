import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/tailor_order_entities.dart';
import '../state/tailor_orders_providers.dart';

/// Asks the tailor for the code the customer reads out when collecting, and
/// records the collection. Pops `true` once the server accepts the code; stays
/// open with the server's message when it doesn't.
class CollectionCodeDialog extends ConsumerStatefulWidget {
  final String orderId;

  const CollectionCodeDialog({super.key, required this.orderId});

  @override
  ConsumerState<CollectionCodeDialog> createState() =>
      _CollectionCodeDialogState();
}

class _CollectionCodeDialogState extends ConsumerState<CollectionCodeDialog> {
  static const int _codeLength = 4;

  final _codeController = TextEditingController();
  String? _error;
  bool _isSubmitting = false;

  @override
  void dispose() {
    _codeController.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final code = _codeController.text;
    if (code.length != _codeLength) {
      setState(() => _error = 'Enter all 4 digits.');
      return;
    }
    setState(() {
      _isSubmitting = true;
      _error = null;
    });
    try {
      await ref
          .read(tailorOrderDetailControllerProvider(widget.orderId).notifier)
          .applyTransition(
            OrderTransitionRequest(
              to: OrderStatus.delivered,
              collectionCode: code,
            ),
          );
      if (mounted) Navigator.of(context).pop(true);
    } on AppFailure catch (failure) {
      if (!mounted) return;
      _codeController.clear();
      setState(() {
        _isSubmitting = false;
        _error = failure.message;
      });
    }
  }

  @override
  Widget build(BuildContext context) {
    return AlertDialog(
      title: const Text('Enter the collection code'),
      content: SingleChildScrollView(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Give the customer the garment, then ask for the 4-digit code in their TailorFit app.',
              style: AppTextStyles.body(fontSize: 14),
            ),
            const SizedBox(height: 16),
            TextField(
              key: const Key('collection_code_field'),
              controller: _codeController,
              autofocus: true,
              enabled: !_isSubmitting,
              keyboardType: TextInputType.number,
              maxLength: _codeLength,
              inputFormatters: [FilteringTextInputFormatter.digitsOnly],
              decoration: InputDecoration(
                labelText: '4-digit collection code',
                hintText: '0000',
                errorText: _error,
                errorMaxLines: 4,
              ),
            ),
          ],
        ),
      ),
      actions: [
        TextButton(
          onPressed:
              _isSubmitting ? null : () => Navigator.of(context).pop(false),
          child: const Text('Cancel'),
        ),
        FilledButton(
          key: const Key('submit_collection_code_button'),
          onPressed: _isSubmitting ? null : _submit,
          child: const Text('Confirm collection'),
        ),
      ],
    );
  }
}
