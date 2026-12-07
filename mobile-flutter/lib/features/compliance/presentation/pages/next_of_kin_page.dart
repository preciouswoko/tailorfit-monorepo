import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../core/utils/validators.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../domain/entities/due_diligence.dart';
import '../state/compliance_provider.dart';

class NextOfKinPage extends ConsumerStatefulWidget {
  const NextOfKinPage({super.key});

  @override
  ConsumerState<NextOfKinPage> createState() => _NextOfKinPageState();
}

class _NextOfKinPageState extends ConsumerState<NextOfKinPage> {
  final _formKey = GlobalKey<FormState>();
  final _nameController = TextEditingController();
  final _relationshipController = TextEditingController();
  final _phoneController = TextEditingController();
  final _addressController = TextEditingController();

  bool _hydrated = false;
  bool _saving = false;
  Map<String, String> _fieldErrors = {};
  String? _formError;

  @override
  void dispose() {
    _nameController.dispose();
    _relationshipController.dispose();
    _phoneController.dispose();
    _addressController.dispose();
    super.dispose();
  }

  void _hydrateFromStatus(DueDiligenceStatus status) {
    if (_hydrated) return;
    _hydrated = true;
    final kin = status.nextOfKin;
    if (kin != null) {
      _nameController.text = kin.fullName;
      _relationshipController.text = kin.relationship;
      _phoneController.text = kin.phoneNumber;
      _addressController.text = kin.address;
    }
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

    setState(() => _saving = true);
    try {
      await ref.read(complianceRepositoryProvider).saveNextOfKin(
            NextOfKin(
              fullName: _nameController.text,
              relationship: _relationshipController.text,
              phoneNumber: _phoneController.text,
              address: _addressController.text,
            ),
          );
      ref.invalidate(dueDiligenceStatusProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Next of kin saved.')),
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
    final statusAsync = ref.watch(dueDiligenceStatusProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Next of Kin')),
      body: statusAsync.when(
        loading: () => const RingTLoadingView(
          message: 'Loading due diligence details...',
        ),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(dueDiligenceStatusProvider),
        ),
        data: (status) {
          _hydrateFromStatus(status);
          return SafeArea(
            child: SingleChildScrollView(
              padding: const EdgeInsets.all(24),
              child: Form(
                key: _formKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Emergency contact',
                      style: AppTextStyles.display(fontSize: 26),
                    ),
                    const SizedBox(height: 8),
                    Text(
                      'Add someone TailorFit can reach in an emergency. Saving again replaces your current next of kin.',
                      style: AppTextStyles.body(color: AppColors.muted),
                    ),
                    const SizedBox(height: 22),
                    TailorFitTextField(
                      controller: _nameController,
                      label: 'Full name',
                      hint: 'Chinedu Okafor',
                      errorText: _fieldErrors['fullName'],
                      maxLength: 120,
                      onChanged: (_) => _clearFieldError('fullName'),
                      validator: Validators.fullName,
                    ),
                    const SizedBox(height: 14),
                    TailorFitTextField(
                      controller: _relationshipController,
                      label: 'Relationship',
                      hint: 'Brother, Spouse, Parent',
                      errorText: _fieldErrors['relationship'],
                      maxLength: 60,
                      onChanged: (_) => _clearFieldError('relationship'),
                      validator: (v) => (v == null || v.trim().isEmpty)
                          ? 'Relationship is required.'
                          : null,
                    ),
                    const SizedBox(height: 14),
                    TailorFitTextField(
                      controller: _phoneController,
                      label: 'Phone number',
                      hint: '+2348012345678',
                      keyboardType: TextInputType.phone,
                      errorText: _fieldErrors['phoneNumber'],
                      onChanged: (_) => _clearFieldError('phoneNumber'),
                      validator: (v) {
                        if (v == null || v.trim().isEmpty) {
                          return 'Phone number is required.';
                        }
                        return Validators.optionalPhone(v);
                      },
                    ),
                    const SizedBox(height: 14),
                    TailorFitTextField(
                      controller: _addressController,
                      label: 'Home address',
                      hint: '14 Admiralty Way, Lekki Phase 1, Lagos',
                      maxLines: 3,
                      maxLength: 300,
                      textInputAction: TextInputAction.done,
                      errorText: _fieldErrors['address'],
                      onChanged: (_) => _clearFieldError('address'),
                      validator: (v) => (v == null || v.trim().isEmpty)
                          ? 'Address is required.'
                          : null,
                    ),
                    if (_formError != null) ...[
                      const SizedBox(height: 16),
                      ErrorBanner(message: _formError!),
                    ],
                    const SizedBox(height: 24),
                    TailorFitPrimaryButton(
                      label: 'Save Next of Kin',
                      isLoading: _saving,
                      onPressed: _submit,
                    ),
                  ],
                ),
              ),
            ),
          );
        },
      ),
    );
  }
}
