import 'package:flutter/material.dart';

import '../../core/utils/validators.dart';
import '../themes/app_colors.dart';
import '../themes/app_text_styles.dart';

class CountryDialOption {
  final String isoCode;
  final String name;
  final String dialCode;
  final String flag;

  const CountryDialOption({
    required this.isoCode,
    required this.name,
    required this.dialCode,
    required this.flag,
  });
}

const List<CountryDialOption> kCountryDialOptions = [
  CountryDialOption(
      isoCode: 'NG', name: 'Nigeria', dialCode: '+234', flag: '🇳🇬'),
  CountryDialOption(
      isoCode: 'GH', name: 'Ghana', dialCode: '+233', flag: '🇬🇭'),
  CountryDialOption(
      isoCode: 'GB', name: 'United Kingdom', dialCode: '+44', flag: '🇬🇧'),
  CountryDialOption(
      isoCode: 'US', name: 'United States', dialCode: '+1', flag: '🇺🇸'),
  CountryDialOption(
      isoCode: 'CA', name: 'Canada', dialCode: '+1', flag: '🇨🇦'),
  CountryDialOption(
      isoCode: 'KE', name: 'Kenya', dialCode: '+254', flag: '🇰🇪'),
  CountryDialOption(
      isoCode: 'ZA', name: 'South Africa', dialCode: '+27', flag: '🇿🇦'),
  CountryDialOption(
      isoCode: 'CM', name: 'Cameroon', dialCode: '+237', flag: '🇨🇲'),
  CountryDialOption(
      isoCode: 'BJ', name: 'Benin', dialCode: '+229', flag: '🇧🇯'),
  CountryDialOption(
      isoCode: 'CI', name: 'Cote d\'Ivoire', dialCode: '+225', flag: '🇨🇮'),
  CountryDialOption(
      isoCode: 'SN', name: 'Senegal', dialCode: '+221', flag: '🇸🇳'),
  CountryDialOption(
      isoCode: 'TZ', name: 'Tanzania', dialCode: '+255', flag: '🇹🇿'),
  CountryDialOption(
      isoCode: 'UG', name: 'Uganda', dialCode: '+256', flag: '🇺🇬'),
  CountryDialOption(
      isoCode: 'ET', name: 'Ethiopia', dialCode: '+251', flag: '🇪🇹'),
  CountryDialOption(
      isoCode: 'EG', name: 'Egypt', dialCode: '+20', flag: '🇪🇬'),
  CountryDialOption(
      isoCode: 'AE',
      name: 'United Arab Emirates',
      dialCode: '+971',
      flag: '🇦🇪'),
  CountryDialOption(
      isoCode: 'DE', name: 'Germany', dialCode: '+49', flag: '🇩🇪'),
  CountryDialOption(
      isoCode: 'FR', name: 'France', dialCode: '+33', flag: '🇫🇷'),
  CountryDialOption(
      isoCode: 'IE', name: 'Ireland', dialCode: '+353', flag: '🇮🇪'),
  CountryDialOption(
      isoCode: 'AU', name: 'Australia', dialCode: '+61', flag: '🇦🇺'),
  CountryDialOption(
      isoCode: 'IN', name: 'India', dialCode: '+91', flag: '🇮🇳'),
];

/// Splits a stored number such as `+2348031234567` into its country and the
/// part people type themselves. Numbers without a country code, or from a
/// country not in the list, are kept whole.
({CountryDialOption country, String local}) splitPhoneNumber(String? stored) {
  final raw = stored?.trim() ?? '';
  // Longest dial code first (e.g. +234 before +20).
  final byLength = [...kCountryDialOptions]
    ..sort((a, b) => b.dialCode.length.compareTo(a.dialCode.length));
  for (final option in byLength) {
    if (raw.startsWith(option.dialCode)) {
      return (country: option, local: raw.substring(option.dialCode.length));
    }
  }
  return (country: kCountryDialOptions.first, local: raw);
}

/// Phone input with a searchable country dial code picker. Keeps a single
/// [TextFormField] internally and automatically normalizes local trunk zeros
/// (e.g. `07068929971` + `+234` -> `+2347068929971`).
class PhoneNumberField extends StatelessWidget {
  final TextEditingController controller;
  final CountryDialOption selectedCountry;
  final ValueChanged<CountryDialOption> onCountryChanged;
  final String label;
  final String? hint;
  final bool requiredField;
  final bool enabled;
  final String? errorText;
  final String? helperText;
  final VoidCallback? onChanged;
  final AutovalidateMode? autovalidateMode;
  final TextInputAction textInputAction;

  const PhoneNumberField({
    super.key,
    required this.controller,
    required this.selectedCountry,
    required this.onCountryChanged,
    this.label = 'Phone number (optional)',
    this.hint,
    this.requiredField = false,
    this.enabled = true,
    this.errorText,
    this.helperText,
    this.onChanged,
    this.autovalidateMode,
    this.textInputAction = TextInputAction.next,
  });

  String? _validate(String? value) {
    final trimmed = value?.trim() ?? '';
    if (trimmed.isEmpty) {
      return requiredField ? 'Phone number is required.' : null;
    }
    return Validators.optionalLocalPhone(selectedCountry.dialCode, trimmed);
  }

  Future<void> _openPicker(BuildContext context) async {
    final picked = await showModalBottomSheet<CountryDialOption>(
      context: context,
      isScrollControlled: true,
      backgroundColor: AppColors.ivory,
      shape: const RoundedRectangleBorder(
        borderRadius: BorderRadius.vertical(top: Radius.circular(20)),
      ),
      builder: (_) => _CountryPickerSheet(selected: selectedCountry),
    );
    if (picked != null) {
      onCountryChanged(picked);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Column(
      crossAxisAlignment: CrossAxisAlignment.start,
      children: [
        Text(label, style: AppTextStyles.label(color: AppColors.ink)),
        const SizedBox(height: 6),
        Row(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            InkWell(
              key: const Key('country_code_picker_button'),
              onTap: enabled ? () => _openPicker(context) : null,
              borderRadius: BorderRadius.circular(12),
              child: Container(
                height: 52,
                padding: const EdgeInsets.symmetric(horizontal: 10),
                decoration: BoxDecoration(
                  color: AppColors.card,
                  borderRadius: BorderRadius.circular(12),
                  border: Border.all(color: AppColors.border),
                ),
                child: Row(
                  mainAxisSize: MainAxisSize.min,
                  children: [
                    Text(
                      selectedCountry.flag,
                      style: const TextStyle(fontSize: 18),
                    ),
                    const SizedBox(width: 6),
                    Text(
                      selectedCountry.dialCode,
                      style: AppTextStyles.body(
                        fontSize: 14,
                        fontWeight: FontWeight.w600,
                      ),
                    ),
                    const SizedBox(width: 2),
                    const Icon(
                      Icons.keyboard_arrow_down_rounded,
                      size: 18,
                      color: AppColors.muted,
                    ),
                  ],
                ),
              ),
            ),
            const SizedBox(width: 8),
            Expanded(
              child: TextFormField(
                controller: controller,
                keyboardType: TextInputType.phone,
                textInputAction: textInputAction,
                enabled: enabled,
                validator: _validate,
                autovalidateMode: autovalidateMode,
                onChanged: onChanged == null ? null : (_) => onChanged!(),
                style: AppTextStyles.body(),
                decoration: InputDecoration(
                  hintText: hint ??
                      (selectedCountry.isoCode == 'NG' ? '0803 123 4567' : null),
                  errorText: errorText,
                  errorMaxLines: 2,
                  helperText: helperText,
                  helperMaxLines: 3,
                  hintStyle: AppTextStyles.body(color: AppColors.muted),
                ),
              ),
            ),
          ],
        ),
      ],
    );
  }
}

class _CountryPickerSheet extends StatefulWidget {
  final CountryDialOption selected;

  const _CountryPickerSheet({required this.selected});

  @override
  State<_CountryPickerSheet> createState() => _CountryPickerSheetState();
}

class _CountryPickerSheetState extends State<_CountryPickerSheet> {
  final _searchController = TextEditingController();
  String _query = '';

  @override
  void dispose() {
    _searchController.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final q = _query.trim().toLowerCase();
    final filtered = q.isEmpty
        ? kCountryDialOptions
        : kCountryDialOptions
            .where((c) =>
                c.name.toLowerCase().contains(q) ||
                c.dialCode.contains(q) ||
                c.isoCode.toLowerCase().contains(q))
            .toList();

    return SafeArea(
      child: Padding(
        padding: EdgeInsets.fromLTRB(
          16,
          16,
          16,
          MediaQuery.of(context).viewInsets.bottom + 16,
        ),
        child: SizedBox(
          height: MediaQuery.of(context).size.height * 0.62,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Row(
                children: [
                  Expanded(
                    child: Text(
                      'Select country code',
                      style: AppTextStyles.heading(fontSize: 18),
                    ),
                  ),
                  IconButton(
                    icon: const Icon(Icons.close),
                    onPressed: () => Navigator.of(context).pop(),
                  ),
                ],
              ),
              const SizedBox(height: 8),
              TextField(
                key: const Key('country_code_search_field'),
                controller: _searchController,
                onChanged: (v) => setState(() => _query = v),
                decoration: const InputDecoration(
                  hintText: 'Search country or code (e.g. Nigeria, +44)',
                  prefixIcon: Icon(Icons.search),
                ),
              ),
              const SizedBox(height: 10),
              Expanded(
                child: ListView.separated(
                  itemCount: filtered.length,
                  separatorBuilder: (_, __) => const Divider(height: 1),
                  itemBuilder: (_, index) {
                    final option = filtered[index];
                    final isSelected =
                        option.isoCode == widget.selected.isoCode;
                    return ListTile(
                      key: Key('country_option_${option.isoCode}'),
                      leading: Text(
                        option.flag,
                        style: const TextStyle(fontSize: 22),
                      ),
                      title: Text(option.name, style: AppTextStyles.body()),
                      trailing: Row(
                        mainAxisSize: MainAxisSize.min,
                        children: [
                          Text(
                            option.dialCode,
                            style: AppTextStyles.label(
                              color: isSelected
                                  ? AppColors.oxblood
                                  : AppColors.muted,
                              fontWeight: FontWeight.w700,
                            ),
                          ),
                          if (isSelected) ...[
                            const SizedBox(width: 6),
                            const Icon(
                              Icons.check,
                              size: 18,
                              color: AppColors.oxblood,
                            ),
                          ],
                        ],
                      ),
                      onTap: () => Navigator.of(context).pop(option),
                    );
                  },
                ),
              ),
            ],
          ),
        ),
      ),
    );
  }
}
