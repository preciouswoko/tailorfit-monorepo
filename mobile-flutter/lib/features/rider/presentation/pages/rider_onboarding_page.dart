import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../core/services/camera_photo_picker.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../compliance/domain/entities/due_diligence.dart';
import '../../../compliance/presentation/state/compliance_provider.dart';
import '../../domain/entities/rider_entities.dart';
import '../state/rider_profile_provider.dart';
import '../widgets/rider_verification_banner.dart';

/// Rider profile setup, KYC document upload (camera), and verification review
/// submission. Used both as `/rider/onboarding` and as the first screen in
/// `RiderShellPage` while the rider is not yet Verified.
class RiderOnboardingPage extends ConsumerStatefulWidget {
  final bool embedded;

  const RiderOnboardingPage({
    super.key,
    this.embedded = false,
  });

  @override
  ConsumerState<RiderOnboardingPage> createState() =>
      _RiderOnboardingPageState();
}

class _RiderOnboardingPageState extends ConsumerState<RiderOnboardingPage> {
  final _formKey = GlobalKey<FormState>();
  final _plateCtrl = TextEditingController();
  final _licenceCtrl = TextEditingController();
  final _cityCtrl = TextEditingController();
  final _countryCtrl = TextEditingController();

  VehicleType _vehicleType = VehicleType.motorcycle;
  DateTime? _licenceExpiry;
  bool _hydrated = false;

  @override
  void initState() {
    super.initState();
    _countryCtrl.text = ref.read(riderDefaultCountryCodeProvider);
  }

  @override
  void dispose() {
    _plateCtrl.dispose();
    _licenceCtrl.dispose();
    _cityCtrl.dispose();
    _countryCtrl.dispose();
    super.dispose();
  }

  void _hydrateFromProfile(RiderProfile? profile) {
    if (_hydrated || profile == null) return;
    _hydrated = true;
    _vehicleType = profile.vehicleType;
    _plateCtrl.text = profile.plateNumber;
    _licenceCtrl.text = profile.licenceNumber;
    _licenceExpiry = profile.licenceExpiry;
    _cityCtrl.text = profile.city;
    _countryCtrl.text = profile.countryCode;
  }

  Future<void> _pickLicenceExpiry() async {
    final now = DateTime.now();
    final tomorrow = DateTime(now.year, now.month, now.day + 1);
    final initial =
        (_licenceExpiry != null && _licenceExpiry!.isAfter(tomorrow))
            ? _licenceExpiry!
            : DateTime(now.year + 1, now.month, now.day);
    final picked = await showDatePicker(
      context: context,
      initialDate: initial,
      firstDate: tomorrow,
      lastDate: DateTime(now.year + 20),
    );
    if (picked != null && mounted) {
      setState(() => _licenceExpiry = picked);
    }
  }

  bool _isSensitiveVerifiedChange(RiderProfile existing) {
    final expiry = _licenceExpiry;
    final expiryChanged = expiry != null &&
        (expiry.year != existing.licenceExpiry.year ||
            expiry.month != existing.licenceExpiry.month ||
            expiry.day != existing.licenceExpiry.day);
    return existing.vehicleType != _vehicleType ||
        existing.plateNumber.trim() != _plateCtrl.text.trim() ||
        existing.licenceNumber.trim() != _licenceCtrl.text.trim() ||
        expiryChanged ||
        existing.city.trim().toLowerCase() !=
            _cityCtrl.text.trim().toLowerCase() ||
        existing.countryCode.trim().toUpperCase() !=
            _countryCtrl.text.trim().toUpperCase();
  }

  Future<void> _saveProfile() async {
    if (!(_formKey.currentState?.validate() ?? false)) return;
    final expiry = _licenceExpiry;
    final now = DateTime.now();
    final today = DateTime(now.year, now.month, now.day);
    if (expiry == null || !expiry.isAfter(today)) {
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Please choose a licence expiry date in the future.'),
        ),
      );
      return;
    }

    final existing = ref.read(riderProfileControllerProvider).profile;
    if (existing != null &&
        existing.isVerified &&
        _isSensitiveVerifiedChange(existing)) {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (ctx) => AlertDialog(
          title: Text(
            'Re-review required',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            'Changing your vehicle, licence, or operating zone sends your profile back to Pending review and takes you offline until verified again.',
            style: AppTextStyles.body(fontSize: 14),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(ctx).pop(false),
              child: const Text('Cancel'),
            ),
            FilledButton(
              key: const Key('confirm_verified_profile_change_button'),
              style: FilledButton.styleFrom(
                backgroundColor: AppColors.oxblood,
                foregroundColor: AppColors.champagne,
              ),
              onPressed: () => Navigator.of(ctx).pop(true),
              child: const Text('Save changes'),
            ),
          ],
        ),
      );
      if (confirmed != true || !mounted) return;
    }

    try {
      await ref.read(riderProfileControllerProvider.notifier).saveProfile(
            SaveRiderProfileInput(
              vehicleType: _vehicleType,
              plateNumber: _plateCtrl.text.trim(),
              licenceNumber: _licenceCtrl.text.trim(),
              licenceExpiry: expiry,
              city: _cityCtrl.text.trim(),
              countryCode: _countryCtrl.text.trim().toUpperCase(),
            ),
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Rider profile saved.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _captureAndUploadDocument(RiderDocumentType type) async {
    final picker = ref.read(cameraPhotoPickerProvider);
    final picked = await picker();
    if (picked == null || !mounted) return;
    final contentType =
        picked.contentType == 'image/heic' ? 'image/jpeg' : picked.contentType;
    try {
      await ref.read(riderProfileControllerProvider.notifier).uploadDocument(
            type: type,
            bytes: picked.bytes,
            contentType: contentType,
          );
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text('${type.label} uploaded.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _deleteDocument(RiderDocument doc) async {
    try {
      await ref
          .read(riderProfileControllerProvider.notifier)
          .deleteDocument(doc.documentId);
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text('${doc.type.label} removed.')),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  Future<void> _submitKyc() async {
    try {
      await ref.read(riderProfileControllerProvider.notifier).submitKyc();
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content: Text('Profile submitted for verification review.'),
        ),
      );
    } on AppFailure catch (failure) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(failure.message)),
      );
    }
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(riderProfileControllerProvider);
    final controller = ref.read(riderProfileControllerProvider.notifier);
    _hydrateFromProfile(state.profile);

    final body = LoadingOverlay(
      isLoading: state.isSaving,
      message: 'Saving rider details...',
      child: _buildBody(state, controller),
    );

    if (widget.embedded) return body;

    return Scaffold(
      appBar: AppBar(title: const Text('Rider onboarding & KYC')),
      body: body,
    );
  }

  Widget _buildBody(
    RiderProfileState state,
    RiderProfileController controller,
  ) {
    if (state.error != null && !state.hasLoaded) {
      return ErrorStateView(
        error: state.error!,
        onRetry: () => controller.load(),
      );
    }
    if (state.isLoading && !state.hasLoaded) {
      return const RingTLoadingView(message: 'Loading rider profile...');
    }

    final profile = state.profile;
    final canEditDocs = profile != null && profile.status.canEditDocuments;
    final complianceAsync = ref.watch(dueDiligenceStatusProvider);

    return RefreshIndicator(
      color: AppColors.oxblood,
      onRefresh: () => controller.load(silent: true),
      child: ListView(
        padding: const EdgeInsets.fromLTRB(16, 16, 16, 32),
        children: [
          RiderVerificationBanner(profile: profile),
          const SizedBox(height: 16),
          Card(
            margin: EdgeInsets.zero,
            child: Padding(
              padding: const EdgeInsets.all(16),
              child: Form(
                key: _formKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.start,
                  children: [
                    Text(
                      'Vehicle & licence details',
                      style: AppTextStyles.heading(fontSize: 18),
                    ),
                    const SizedBox(height: 12),
                    DropdownButtonFormField<VehicleType>(
                      key: const Key('rider_vehicle_type_field'),
                      initialValue: _vehicleType,
                      decoration: const InputDecoration(
                        labelText: 'Vehicle type',
                      ),
                      items: [
                        for (final type in VehicleType.values)
                          DropdownMenuItem(
                            value: type,
                            child: Text(type.label),
                          ),
                      ],
                      onChanged: (v) {
                        if (v != null) setState(() => _vehicleType = v);
                      },
                    ),
                    const SizedBox(height: 12),
                    TextFormField(
                      key: const Key('rider_plate_number_field'),
                      controller: _plateCtrl,
                      maxLength: 20,
                      textCapitalization: TextCapitalization.characters,
                      decoration: const InputDecoration(
                        labelText: 'Plate number',
                        hintText: 'LSD-123-AA',
                      ),
                      validator: (v) {
                        final trimmed = v?.trim() ?? '';
                        if (trimmed.isEmpty) {
                          return 'Plate number is required.';
                        }
                        if (trimmed.length > 20) {
                          return 'Plate number must be 20 characters or fewer.';
                        }
                        return null;
                      },
                    ),
                    const SizedBox(height: 8),
                    TextFormField(
                      key: const Key('rider_licence_number_field'),
                      controller: _licenceCtrl,
                      maxLength: 40,
                      decoration: const InputDecoration(
                        labelText: 'Driving licence number',
                      ),
                      validator: (v) {
                        final trimmed = v?.trim() ?? '';
                        if (trimmed.isEmpty) {
                          return 'Driving licence number is required.';
                        }
                        if (trimmed.length > 40) {
                          return 'Licence number must be 40 characters or fewer.';
                        }
                        return null;
                      },
                    ),
                    const SizedBox(height: 8),
                    InkWell(
                      key: const Key('rider_licence_expiry_picker'),
                      onTap: _pickLicenceExpiry,
                      borderRadius: BorderRadius.circular(12),
                      child: InputDecorator(
                        decoration: const InputDecoration(
                          labelText: 'Licence expiry date',
                          suffixIcon: Icon(Icons.calendar_today_outlined),
                        ),
                        child: Text(
                          _licenceExpiry != null
                              ? _formatDate(_licenceExpiry!)
                              : 'Select a future date',
                          style: AppTextStyles.body(
                            color: _licenceExpiry != null
                                ? AppColors.ink
                                : AppColors.muted,
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(height: 12),
                    Row(
                      children: [
                        Expanded(
                          flex: 2,
                          child: TextFormField(
                            key: const Key('rider_city_field'),
                            controller: _cityCtrl,
                            maxLength: 200,
                            decoration: const InputDecoration(
                              labelText: 'Operating city / zone',
                              hintText: 'Lagos',
                              counterText: '',
                            ),
                            validator: (v) => (v?.trim().isEmpty ?? true)
                                ? 'City is required.'
                                : null,
                          ),
                        ),
                        const SizedBox(width: 10),
                        Expanded(
                          child: TextFormField(
                            key: const Key('rider_country_code_field'),
                            controller: _countryCtrl,
                            maxLength: 2,
                            textCapitalization: TextCapitalization.characters,
                            decoration: const InputDecoration(
                              labelText: 'Country',
                              hintText: 'NG',
                              counterText: '',
                            ),
                            validator: (v) {
                              final trimmed = v?.trim().toUpperCase() ?? '';
                              if (!RegExp(r'^[A-Z]{2}$').hasMatch(trimmed)) {
                                return '2-letter code';
                              }
                              return null;
                            },
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 16),
                    TailorFitPrimaryButton(
                      key: const Key('save_rider_profile_button'),
                      label: profile == null
                          ? 'Save profile & continue'
                          : 'Save vehicle & licence details',
                      isLoading: state.isSaving,
                      onPressed: state.isSaving ? null : _saveProfile,
                    ),
                  ],
                ),
              ),
            ),
          ),
          if (profile != null) ...[
            const SizedBox(height: 16),
            _DocumentsChecklistCard(
              profile: profile,
              canEditDocuments: canEditDocs,
              isBusy: state.isSaving,
              onUpload: _captureAndUploadDocument,
              onDelete: _deleteDocument,
              onSubmitKyc: _submitKyc,
            ),
          ],
          const SizedBox(height: 16),
          complianceAsync.when(
            loading: () => const SizedBox.shrink(),
            error: (_, __) => const SizedBox.shrink(),
            data: (compliance) {
              final verified = compliance.guarantors
                  .where((g) => g.status == GuarantorStatus.verified)
                  .length;
              return Card(
                margin: EdgeInsets.zero,
                child: Padding(
                  padding: const EdgeInsets.all(16),
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        'Guarantors & next of kin',
                        style: AppTextStyles.heading(fontSize: 17),
                      ),
                      const SizedBox(height: 6),
                      Text(
                        'Before going online you need 2 guarantors (at least 1 Verified). Added: ${compliance.guarantors.length}, Verified: $verified.',
                        style: AppTextStyles.body(
                          fontSize: 13,
                          color: AppColors.muted,
                        ),
                      ),
                      const SizedBox(height: 10),
                      Wrap(
                        spacing: 8,
                        runSpacing: 8,
                        children: [
                          OutlinedButton(
                            onPressed: () =>
                                context.push('/profile/guarantors'),
                            child: const Text('Guarantors'),
                          ),
                          OutlinedButton(
                            onPressed: () =>
                                context.push('/profile/next-of-kin'),
                            child: const Text('Next of kin'),
                          ),
                        ],
                      ),
                    ],
                  ),
                ),
              );
            },
          ),
        ],
      ),
    );
  }
}

class _DocumentsChecklistCard extends StatelessWidget {
  final RiderProfile profile;
  final bool canEditDocuments;
  final bool isBusy;
  final ValueChanged<RiderDocumentType> onUpload;
  final ValueChanged<RiderDocument> onDelete;
  final VoidCallback onSubmitKyc;

  const _DocumentsChecklistCard({
    required this.profile,
    required this.canEditDocuments,
    required this.isBusy,
    required this.onUpload,
    required this.onDelete,
    required this.onSubmitKyc,
  });

  @override
  Widget build(BuildContext context) {
    final missing = profile.missingDocuments.toSet();
    final canSubmit = canEditDocuments && missing.isEmpty && !isBusy;

    return Card(
      key: const Key('rider_documents_checklist_card'),
      margin: EdgeInsets.zero,
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Required verification photos',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 4),
            Text(
              'Take clear camera photos of your driving licence and your vehicle with the number plate clearly visible.',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 12),
            for (final type in RiderDocumentType.values) ...[
              _DocumentRow(
                type: type,
                document: profile.documentOfType(type),
                isMissing: missing.contains(type),
                canEdit: canEditDocuments && !isBusy,
                onUpload: () => onUpload(type),
                onDelete: onDelete,
              ),
              const SizedBox(height: 10),
            ],
            if (!canEditDocuments)
              Text(
                'Documents are locked while your profile is ${profile.status.label}.',
                style: AppTextStyles.body(
                  fontSize: 12.5,
                  color: AppColors.muted,
                ),
              )
            else ...[
              if (missing.isNotEmpty)
                Padding(
                  padding: const EdgeInsets.only(bottom: 10),
                  child: Text(
                    'Missing: ${missing.map((m) => m.label).join(', ')}',
                    key: const Key('rider_missing_documents_text'),
                    style: AppTextStyles.body(
                      fontSize: 12.5,
                      color: AppColors.error,
                      fontWeight: FontWeight.w500,
                    ),
                  ),
                ),
              TailorFitPrimaryButton(
                key: const Key('submit_rider_kyc_button'),
                label: profile.status == RiderVerificationStatus.rejected
                    ? 'Resubmit for review'
                    : 'Submit for review',
                isLoading: isBusy,
                onPressed: canSubmit ? onSubmitKyc : null,
              ),
            ],
          ],
        ),
      ),
    );
  }
}

class _DocumentRow extends StatelessWidget {
  final RiderDocumentType type;
  final RiderDocument? document;
  final bool isMissing;
  final bool canEdit;
  final VoidCallback onUpload;
  final ValueChanged<RiderDocument> onDelete;

  const _DocumentRow({
    required this.type,
    required this.document,
    required this.isMissing,
    required this.canEdit,
    required this.onUpload,
    required this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final uploaded = document != null && !isMissing;
    return Container(
      padding: const EdgeInsets.all(12),
      decoration: BoxDecoration(
        color: AppColors.ivory,
        borderRadius: BorderRadius.circular(12),
        border: Border.all(
          color: uploaded ? AppColors.success : AppColors.border,
        ),
      ),
      child: Row(
        children: [
          Icon(
            uploaded
                ? Icons.check_circle_outline_rounded
                : Icons.radio_button_unchecked,
            color: uploaded ? AppColors.success : AppColors.muted,
          ),
          const SizedBox(width: 10),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(
                  type.label,
                  style: AppTextStyles.label(fontSize: 14),
                ),
                Text(
                  uploaded ? 'Uploaded' : 'Required — take photo with camera',
                  style: AppTextStyles.body(
                    fontSize: 12,
                    color: uploaded ? AppColors.success : AppColors.muted,
                  ),
                ),
              ],
            ),
          ),
          if (canEdit)
            if (document != null)
              IconButton(
                key: Key('delete_doc_${type.apiValue}'),
                tooltip: 'Remove photo',
                icon: const Icon(Icons.delete_outline, color: AppColors.error),
                onPressed: () => onDelete(document!),
              )
            else
              OutlinedButton.icon(
                key: Key('upload_doc_${type.apiValue}'),
                onPressed: onUpload,
                icon: const Icon(Icons.camera_alt_outlined, size: 16),
                label: const Text('Camera'),
              ),
        ],
      ),
    );
  }
}

String _formatDate(DateTime date) {
  const months = [
    'Jan',
    'Feb',
    'Mar',
    'Apr',
    'May',
    'Jun',
    'Jul',
    'Aug',
    'Sep',
    'Oct',
    'Nov',
    'Dec',
  ];
  return '${date.day} ${months[date.month - 1]} ${date.year}';
}
