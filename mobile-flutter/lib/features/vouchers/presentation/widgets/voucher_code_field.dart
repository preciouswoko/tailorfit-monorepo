import 'package:flutter/material.dart';

import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../domain/entities/voucher_entities.dart';

/// A code field with its button beside it.
class VoucherCodeField extends StatelessWidget {
  final TextEditingController controller;
  final String buttonLabel;
  final String? errorText;
  final bool isBusy;
  final ValueChanged<String> onSubmit;
  final VoidCallback? onChanged;

  const VoucherCodeField({
    super.key,
    required this.controller,
    required this.buttonLabel,
    this.errorText,
    this.isBusy = false,
    required this.onSubmit,
    this.onChanged,
  });

  void _submit() {
    if (!isBusy && controller.text.trim().isNotEmpty) {
      onSubmit(controller.text);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Row(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Expanded(
          child: TextField(
            key: const Key('voucher_code_field'),
            controller: controller,
            enabled: !isBusy,
            maxLength: VoucherRules.codeMaxLength,
            textCapitalization: TextCapitalization.characters,
            autocorrect: false,
            enableSuggestions: false,
            textInputAction: TextInputAction.done,
            style: AppTextStyles.body(),
            onChanged: (_) => onChanged?.call(),
            onSubmitted: (_) => _submit(),
            decoration: InputDecoration(
              labelText: 'Voucher code',
              errorText: errorText,
              errorMaxLines: 3,
              counterText: '',
            ),
          ),
        ),
        const SizedBox(width: 10),
        SizedBox(
          height: 52,
          child: ElevatedButton(
            key: const Key('voucher_code_button'),
            // The app theme makes buttons full width; this one sits in a row.
            style: ElevatedButton.styleFrom(
              minimumSize: const Size(84, 52),
              backgroundColor: AppColors.oxblood,
              foregroundColor: AppColors.champagne,
              side: BorderSide.none,
              shape: RoundedRectangleBorder(
                borderRadius: BorderRadius.circular(14),
              ),
            ),
            onPressed: isBusy ? null : _submit,
            child: isBusy
                ? const RingTLoader(size: 24, darkSurface: true)
                : Text(buttonLabel),
          ),
        ),
      ],
    );
  }
}
