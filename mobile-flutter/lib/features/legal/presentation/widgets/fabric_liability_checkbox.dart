import 'package:flutter/material.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../domain/entities/legal_document.dart';
import 'legal_document_sheet.dart';

/// The separate "I accept" tailors and riders tick for the Fabric Care and
/// Liability Agreement: they pay for fabric damaged or lost through their fault.
/// Shown on its own, never folded into the general terms checkbox.
class FabricLiabilityCheckbox extends StatelessWidget {
  final LegalDocument document;
  final bool value;
  final ValueChanged<bool> onChanged;

  const FabricLiabilityCheckbox({
    super.key,
    required this.document,
    required this.value,
    required this.onChanged,
  });

  @override
  Widget build(BuildContext context) {
    // A Material (not a decorated box) so the checkbox row's ink shows.
    return Padding(
      padding: const EdgeInsets.only(top: 8),
      child: Material(
        color: AppColors.card,
        shape: RoundedRectangleBorder(
          borderRadius: BorderRadius.circular(12),
          side: const BorderSide(color: AppColors.border),
        ),
        child: Padding(
          padding: const EdgeInsets.fromLTRB(4, 4, 8, 8),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              CheckboxListTile(
                key: const Key('fabric-liability-accept'),
                value: value,
                onChanged: (v) => onChanged(v ?? false),
                contentPadding: EdgeInsets.zero,
                activeColor: AppColors.oxblood,
                controlAffinity: ListTileControlAffinity.leading,
                title: Text(
                  "I accept that if a customer's fabric is damaged or lost "
                  'through my fault while I have it, I will pay for it.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    fontWeight: FontWeight.w600,
                  ),
                ),
              ),
              Padding(
                padding: const EdgeInsets.only(left: 12),
                child: TextButton(
                  onPressed: () => LegalDocumentSheet.show(context, document),
                  child: Text(
                    'Read the ${document.title} (v${document.version})',
                    style: AppTextStyles.label(
                      fontSize: 12,
                      color: AppColors.oxblood,
                    ),
                  ),
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
