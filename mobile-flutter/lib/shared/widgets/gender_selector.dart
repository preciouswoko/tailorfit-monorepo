import 'package:flutter/material.dart';

import '../entities/gender.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';

/// Male / Female choice used on accounts and measurement profiles.
class GenderSelector extends StatelessWidget {
  final String label;
  final Gender? value;
  final ValueChanged<Gender>? onChanged;
  final String? errorText;

  /// Keeps chip keys apart when two selectors can be on one screen.
  final String keyPrefix;

  const GenderSelector({
    super.key,
    this.label = 'Gender',
    required this.value,
    required this.onChanged,
    this.errorText,
    this.keyPrefix = 'gender',
  });

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(
          label,
          style: AppTextStyles.label(fontSize: 13.5, color: AppColors.ink),
        ),
        const SizedBox(height: 8),
        Wrap(
          spacing: 8,
          runSpacing: 8,
          children: [
            for (final gender in Gender.values)
              ChoiceChip(
                key: Key('${keyPrefix}_${gender.apiValue}'),
                selected: value == gender,
                selectedColor: AppColors.oxblood,
                backgroundColor: AppColors.card,
                checkmarkColor: AppColors.ivory,
                side: BorderSide(
                  color: value == gender ? AppColors.oxblood : AppColors.border,
                ),
                label: Text(
                  gender.label,
                  style: AppTextStyles.label(
                    fontSize: 13,
                    color: value == gender ? AppColors.ivory : AppColors.ink,
                  ),
                ),
                onSelected:
                    onChanged == null ? null : (_) => onChanged!(gender),
              ),
          ],
        ),
        if (errorText != null) ...[
          const SizedBox(height: 6),
          Text(
            errorText!,
            style: AppTextStyles.body(fontSize: 12.5, color: AppColors.error),
          ),
        ],
      ],
    );
  }
}

/// Asks for the gender of a profile saved before the app asked for it. One tap
/// saves it.
class MissingGenderPrompt extends StatefulWidget {
  final String profileName;

  /// True for the customer's own measurements.
  final bool isSelf;
  final Future<void> Function(Gender gender) onSave;

  const MissingGenderPrompt({
    super.key,
    required this.profileName,
    required this.isSelf,
    required this.onSave,
  });

  @override
  State<MissingGenderPrompt> createState() => _MissingGenderPromptState();
}

class _MissingGenderPromptState extends State<MissingGenderPrompt> {
  Gender? _saving;
  String? _error;

  Future<void> _save(Gender gender) async {
    setState(() {
      _saving = gender;
      _error = null;
    });
    try {
      await widget.onSave(gender);
    } catch (_) {
      if (mounted) {
        setState(() => _error = 'Could not save that. Please try again.');
      }
    } finally {
      if (mounted) setState(() => _saving = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Container(
      width: double.infinity,
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: AppColors.champagne.withValues(alpha: 0.25),
        borderRadius: BorderRadius.circular(12),
        border: Border.all(color: AppColors.gold.withValues(alpha: 0.55)),
      ),
      child: GenderSelector(
        keyPrefix: 'missing_gender',
        label: '${widget.isSelf ? 'Are you' : 'Is "${widget.profileName}"'} '
            'male or female? Your tailor needs this to cut the clothes.',
        value: _saving,
        errorText: _error,
        onChanged: _saving == null ? _save : null,
      ),
    );
  }
}
