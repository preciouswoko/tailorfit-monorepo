import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/phone_number_field.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../domain/entities/due_diligence.dart';
import '../state/compliance_provider.dart';

class GuarantorFormPage extends ConsumerStatefulWidget {
  final Guarantor? existing;

  const GuarantorFormPage({super.key, this.existing});

  @override
  ConsumerState<GuarantorFormPage> createState() => _GuarantorFormPageState();
}

class _GuarantorFormPageState extends ConsumerState<GuarantorFormPage> {
  final _formKey = GlobalKey<FormState>();
  late final TextEditingController _nameController;
  late final TextEditingController _phoneController;
  late final TextEditingController _emailController;
  late final TextEditingController _addressController;
  late final TextEditingController _occupationController;
  late final TextEditingController _relationshipController;
  late final TextEditingController _idNumberController;
  late GuarantorIdType _idType;

  CountryDialOption _phoneCountry = kCountryDialOptions.first;
  bool _saving = false;
  Map<String, String> _fieldErrors = {};
  String? _formError;

  bool get _isEditing => widget.existing != null;

  @override
  void initState() {
    super.initState();
    final g = widget.existing;
    _nameController = TextEditingController(text: g?.fullName ?? '');
    final phone = splitPhoneNumber(g?.phoneNumber);
    _phoneCountry = phone.country;
    _phoneController = TextEditingController(text: phone.local);
    _emailController = TextEditingController(text: g?.email ?? '');
    _addressController = TextEditingController(text: g?.address ?? '');
    _occupationController = TextEditingController(text: g?.occupation ?? '');
    _relationshipController =
        TextEditingController(text: g?.relationship ?? '');
    // Masked ID numbers returned by GET must be re-entered when editing.
    _idNumberController = TextEditingController();
    _idType = g?.idType ?? GuarantorIdType.nin;
  }

  @override
  void dispose() {
    _nameController.dispose();
    _phoneController.dispose();
    _emailController.dispose();
    _addressController.dispose();
    _occupationController.dispose();
    _relationshipController.dispose();
    _idNumberController.dispose();
    super.dispose();
  }

  void _clearFieldError(String field) {
    if (_fieldErrors.containsKey(field)) {
      setState(() {
        _fieldErrors = Map<String, String>.from(_fieldErrors)..remove(field);
      });
    }
  }

  Future<void> _submit() async {
    setState(() {
      _fieldErrors = {};
      _formError = null;
    });
    if (!_formKey.currentState!.validate()) return;

    final input = GuarantorInput(
      fullName: _nameController.text,
      phoneNumber: Validators.combineCountryAndPhone(
                _phoneCountry.dialCode,
                _phoneController.text,
              ),
      email:
          _emailController.text.trim().isEmpty ? null : _emailController.text,
      address: _addressController.text,
      occupation: _occupationController.text,
      relationship: _relationshipController.text,
      idType: _idType,
      idNumber: _idNumberController.text,
    );

    setState(() => _saving = true);
    try {
      final repo = ref.read(complianceRepositoryProvider);
      if (_isEditing) {
        await repo.updateGuarantor(widget.existing!.id, input);
      } else {
        await repo.addGuarantor(input);
      }
      ref.invalidate(dueDiligenceStatusProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(
            content: Text(
              _isEditing
                  ? 'Guarantor updated and sent for review.'
                  : 'Guarantor added and sent for review.',
            ),
          ),
        );
        Navigator.of(context).maybePop();
      }
    } on ValidationFailure catch (f) {
      if (mounted) {
        setState(() {
          _fieldErrors = f.fieldErrors;
          _formError = f.fieldErrors.isEmpty ? f.message : null;
        });
      }
    } on AppFailure catch (f) {
      if (mounted) setState(() => _formError = f.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(
        title: Text(_isEditing ? 'Edit Guarantor' : 'Add Guarantor'),
      ),
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.all(24),
          child: Form(
            key: _formKey,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  _isEditing ? 'Update guarantor details' : 'Guarantor details',
                  style: AppTextStyles.display(fontSize: 26),
                ),
                const SizedBox(height: 6),
                Text(
                  'TailorFit will contact your guarantor and verify their ID and address.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 20),
                TailorFitTextField(
                  controller: _nameController,
                  label: 'Full name',
                  hint: 'Tunde Adeyemi',
                  maxLength: 120,
                  errorText: _fieldErrors['fullName'],
                  onChanged: (_) => _clearFieldError('fullName'),
                  validator: Validators.fullName,
                ),
                const SizedBox(height: 14),
                PhoneNumberField(
                  controller: _phoneController,
                  selectedCountry: _phoneCountry,
                  onCountryChanged: (c) => setState(() => _phoneCountry = c),
                  label: 'Phone number',
                  requiredField: true,
                  errorText: _fieldErrors['phoneNumber'],
                  onChanged: () => _clearFieldError('phoneNumber'),
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _emailController,
                  label: 'Email address (optional)',
                  hint: 'guarantor@example.com',
                  keyboardType: TextInputType.emailAddress,
                  errorText: _fieldErrors['email'],
                  onChanged: (_) => _clearFieldError('email'),
                  validator: (v) {
                    if (v == null || v.trim().isEmpty) return null;
                    return Validators.email(v);
                  },
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _relationshipController,
                  label: 'Relationship',
                  hint: 'Employer, Uncle, Community Leader',
                  maxLength: 60,
                  errorText: _fieldErrors['relationship'],
                  onChanged: (_) => _clearFieldError('relationship'),
                  validator: (v) => (v == null || v.trim().isEmpty)
                      ? 'Relationship is required.'
                      : null,
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _occupationController,
                  label: 'Occupation',
                  hint: 'Civil Servant, Business Owner',
                  maxLength: 100,
                  errorText: _fieldErrors['occupation'],
                  onChanged: (_) => _clearFieldError('occupation'),
                  validator: (v) => (v == null || v.trim().isEmpty)
                      ? 'Occupation is required.'
                      : null,
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _addressController,
                  label: 'Address',
                  hint: '22 Allen Avenue, Ikeja, Lagos',
                  maxLines: 3,
                  maxLength: 300,
                  errorText: _fieldErrors['address'],
                  onChanged: (_) => _clearFieldError('address'),
                  validator: (v) => (v == null || v.trim().isEmpty)
                      ? 'Address is required.'
                      : null,
                ),
                const SizedBox(height: 14),
                Text('ID type',
                    style: AppTextStyles.label(color: AppColors.ink)),
                const SizedBox(height: 6),
                DropdownButtonFormField<GuarantorIdType>(
                  initialValue: _idType,
                  decoration: InputDecoration(
                    errorText: _fieldErrors['idType'],
                  ),
                  items: GuarantorIdType.values
                      .map(
                        (t) => DropdownMenuItem(
                          value: t,
                          child: Text(t.displayLabel),
                        ),
                      )
                      .toList(),
                  onChanged: (v) {
                    if (v != null) {
                      setState(() => _idType = v);
                      _clearFieldError('idType');
                    }
                  },
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _idNumberController,
                  label: 'ID number',
                  hint: _isEditing
                      ? 'Re-enter full ID number'
                      : 'Enter full ID number',
                  maxLength: 40,
                  textInputAction: TextInputAction.done,
                  errorText: _fieldErrors['idNumber'],
                  onChanged: (_) => _clearFieldError('idNumber'),
                  validator: (v) => (v == null || v.trim().isEmpty)
                      ? 'ID number is required.'
                      : null,
                ),
                if (_formError != null) ...[
                  const SizedBox(height: 16),
                  ErrorBanner(message: _formError!),
                ],
                const SizedBox(height: 24),
                TailorFitPrimaryButton(
                  label: _isEditing ? 'Update Guarantor' : 'Submit Guarantor',
                  isLoading: _saving,
                  onPressed: _submit,
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }
}
