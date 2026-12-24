import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/security/biometric_login_store.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/entities/gender.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/gender_selector.dart';
import '../../../../shared/widgets/phone_number_field.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../../legal/domain/entities/legal_document.dart';
import '../../../legal/presentation/state/legal_provider.dart';
import '../../../legal/presentation/widgets/fabric_liability_checkbox.dart';
import '../../../legal/presentation/widgets/legal_document_sheet.dart';
import '../../domain/entities/user_role.dart';
import '../state/auth_controller.dart';

class RegisterPage extends ConsumerStatefulWidget {
  const RegisterPage({super.key});

  @override
  ConsumerState<RegisterPage> createState() => _RegisterPageState();
}

class _RegisterPageState extends ConsumerState<RegisterPage> {
  final _formKey = GlobalKey<FormState>();
  final _nameController = TextEditingController();
  final _emailController = TextEditingController();
  final _phoneController = TextEditingController();
  final _passwordController = TextEditingController();

  UserRole _selectedRole = UserRole.customer;
  CountryDialOption _selectedCountry = kCountryDialOptions.first;
  Gender? _gender;
  bool _obscurePassword = true;
  bool _acceptedTerms = false;
  bool _acceptedFabricLiability = false;
  bool _hasAttemptedSubmit = false;
  String? _termsError;

  static const List<UserRole> _selfRegisterRoles = [
    UserRole.customer,
    UserRole.tailor,
    UserRole.rider,
  ];

  @override
  void initState() {
    super.initState();
    _selectedRole = ref.read(preferredLoginRoleProvider);
  }

  @override
  void dispose() {
    _nameController.dispose();
    _emailController.dispose();
    _phoneController.dispose();
    _passwordController.dispose();
    super.dispose();
  }

  Future<void> _submit(List<LegalDocument> docs) async {
    setState(() {
      _hasAttemptedSubmit = true;
      _termsError = null;
    });
    if (!_formKey.currentState!.validate() || _gender == null) return;
    if (!_acceptedTerms || docs.isEmpty) {
      setState(() {
        _termsError = 'Please accept the current legal documents to continue.';
      });
      return;
    }
    if (docs.any((d) => d.isFabricLiability) && !_acceptedFabricLiability) {
      setState(() {
        _termsError =
            'Tick "I accept" for the fabric liability agreement to continue.';
      });
      return;
    }

    final normalizedPhone = _phoneController.text.trim().isEmpty
        ? null
        : Validators.combineCountryAndPhone(
            _selectedCountry.dialCode,
            _phoneController.text,
          );

    await ref.read(authControllerProvider.notifier).register(
          email: _emailController.text.trim(),
          password: _passwordController.text,
          fullName: _nameController.text.trim(),
          role: _selectedRole,
          phoneNumber: normalizedPhone,
          gender: _gender,
          acceptedTerms: docs.map((d) => d.toReference()).toList(),
        );
  }

  @override
  Widget build(BuildContext context) {
    final authState = ref.watch(authControllerProvider);
    final legalAsync = ref.watch(
      currentLegalDocumentsProvider(_selectedRole.apiValue),
    );

    return Scaffold(
      body: SafeArea(
        child: SingleChildScrollView(
          padding: const EdgeInsets.fromLTRB(24, 24, 24, 28),
          child: Form(
            key: _formKey,
            autovalidateMode: _hasAttemptedSubmit
                ? AutovalidateMode.onUserInteraction
                : AutovalidateMode.disabled,
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  'Create account',
                  style: AppTextStyles.display(fontSize: 30),
                ),
                const SizedBox(height: 6),
                Text(
                  'Join TailorFit as a Customer, Tailor, or Rider.',
                  style: AppTextStyles.body(color: AppColors.muted),
                ),
                const SizedBox(height: 20),
                Text('I am joining as',
                    style: AppTextStyles.label(color: AppColors.ink)),
                const SizedBox(height: 8),
                Wrap(
                  spacing: 8,
                  children: _selfRegisterRoles.map((role) {
                    final selected = role == _selectedRole;
                    return ChoiceChip(
                      label: Text(role.apiValue),
                      selected: selected,
                      selectedColor: AppColors.oxblood,
                      labelStyle: AppTextStyles.label(
                        color: selected ? AppColors.champagne : AppColors.ink,
                      ),
                      onSelected: (_) => setState(() {
                        _selectedRole = role;
                        _acceptedTerms = false;
                        _acceptedFabricLiability = false;
                      }),
                    );
                  }).toList(),
                ),
                const SizedBox(height: 18),
                TailorFitTextField(
                  controller: _nameController,
                  label: 'Full name',
                  hint: 'Amaka Okafor',
                  validator: Validators.fullName,
                ),
                const SizedBox(height: 14),
                GenderSelector(
                  value: _gender,
                  onChanged: (g) => setState(() => _gender = g),
                  errorText: _hasAttemptedSubmit && _gender == null
                      ? 'Choose male or female.'
                      : null,
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _emailController,
                  label: 'Email address',
                  hint: 'amaka@example.com',
                  keyboardType: TextInputType.emailAddress,
                  validator: Validators.email,
                ),
                const SizedBox(height: 14),
                PhoneNumberField(
                  controller: _phoneController,
                  selectedCountry: _selectedCountry,
                  onCountryChanged: (country) => setState(() {
                    _selectedCountry = country;
                    if (_hasAttemptedSubmit) {
                      _formKey.currentState?.validate();
                    }
                  }),
                ),
                const SizedBox(height: 14),
                TailorFitTextField(
                  controller: _passwordController,
                  label: 'Password',
                  hint: 'At least 8 characters',
                  obscureText: _obscurePassword,
                  textInputAction: TextInputAction.done,
                  validator: Validators.password,
                  suffixIcon: IconButton(
                    icon: Icon(
                      _obscurePassword
                          ? Icons.visibility_outlined
                          : Icons.visibility_off_outlined,
                      color: AppColors.muted,
                    ),
                    onPressed: () =>
                        setState(() => _obscurePassword = !_obscurePassword),
                  ),
                ),
                const SizedBox(height: 18),
                _buildTermsSection(legalAsync),
                if (_termsError != null) ...[
                  const SizedBox(height: 12),
                  ErrorBanner(message: _termsError!),
                ],
                if (authState.errorMessage != null) ...[
                  const SizedBox(height: 12),
                  ErrorBanner(message: authState.errorMessage!),
                ],
                const SizedBox(height: 20),
                TailorFitPrimaryButton(
                  label: 'Create Account',
                  isLoading: authState.isBusy,
                  onPressed: legalAsync.maybeWhen(
                    data: (docs) => () => _submit(docs),
                    orElse: () => null,
                  ),
                ),
                const SizedBox(height: 16),
                Row(
                  mainAxisAlignment: MainAxisAlignment.center,
                  children: [
                    Text(
                      'Already have an account?',
                      style: AppTextStyles.body(color: AppColors.muted),
                    ),
                    TextButton(
                      onPressed: () {
                        ref.read(authControllerProvider.notifier).clearError();
                        context.go('/login');
                      },
                      child: Text(
                        'Sign in',
                        style: AppTextStyles.label(color: AppColors.oxblood),
                      ),
                    ),
                  ],
                ),
              ],
            ),
          ),
        ),
      ),
    );
  }

  Widget _buildTermsSection(AsyncValue<List<LegalDocument>> legalAsync) {
    return legalAsync.when(
      loading: () => Row(
        children: [
          const RingTLoader(size: 24, darkSurface: false),
          const SizedBox(width: 10),
          Text(
            'Loading current legal terms...',
            style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
          ),
        ],
      ),
      error: (err, _) => Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          ErrorBanner(message: 'Could not load legal terms: $err'),
          TextButton(
            onPressed: () => ref.invalidate(
              currentLegalDocumentsProvider(_selectedRole.apiValue),
            ),
            child: const Text('Retry'),
          ),
        ],
      ),
      data: (docs) => Column(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          CheckboxListTile(
            value: _acceptedTerms,
            onChanged: (v) => setState(() => _acceptedTerms = v ?? false),
            contentPadding: EdgeInsets.zero,
            activeColor: AppColors.oxblood,
            controlAffinity: ListTileControlAffinity.leading,
            title: Text(
              'I accept the current TailorFit legal documents for ${_selectedRole.apiValue}s:',
              style: AppTextStyles.body(fontSize: 13),
            ),
          ),
          Wrap(
            spacing: 8,
            runSpacing: 4,
            children: docs
                .map(
                  (doc) => ActionChip(
                    label: Text(
                      '${doc.title} (v${doc.version})',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: AppColors.oxblood,
                      ),
                    ),
                    backgroundColor: AppColors.card,
                    side: const BorderSide(color: AppColors.border),
                    onPressed: () => LegalDocumentSheet.show(context, doc),
                  ),
                )
                .toList(),
          ),
          for (final doc in docs.where((d) => d.isFabricLiability))
            FabricLiabilityCheckbox(
              document: doc,
              value: _acceptedFabricLiability,
              onChanged: (v) => setState(() => _acceptedFabricLiability = v),
            ),
        ],
      ),
    );
  }
}
