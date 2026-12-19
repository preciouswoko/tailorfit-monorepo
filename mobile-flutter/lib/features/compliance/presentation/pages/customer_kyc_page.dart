import 'dart:typed_data';

import 'package:file_picker/file_picker.dart';
import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:image_picker/image_picker.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../../../shared/widgets/tailorfit_text_field.dart';
import '../../domain/entities/customer_kyc.dart';
import '../state/compliance_provider.dart';
import '../state/customer_kyc_provider.dart';

class PickedKycFile {
  final Uint8List bytes;
  final String contentType;
  final String fileName;

  const PickedKycFile({
    required this.bytes,
    required this.contentType,
    required this.fileName,
  });
}

typedef KycFilePicker = Future<PickedKycFile?> Function(
  CustomerKycDocumentType type,
);

class CustomerKycPage extends ConsumerStatefulWidget {
  final KycFilePicker? filePicker;

  const CustomerKycPage({super.key, this.filePicker});

  @override
  ConsumerState<CustomerKycPage> createState() => _CustomerKycPageState();
}

class _CustomerKycPageState extends ConsumerState<CustomerKycPage> {
  final _formKey = GlobalKey<FormState>();
  final _idNumberController = TextEditingController();
  final _imagePicker = ImagePicker();

  CustomerIdType _selectedIdType = CustomerIdType.nin;
  bool _hydrated = false;
  bool _saving = false;
  bool _submitting = false;
  CustomerKycDocumentType? _uploadingType;
  String? _deletingDocId;
  String? _formError;

  @override
  void dispose() {
    _idNumberController.dispose();
    super.dispose();
  }

  void _hydrateFromKyc(CustomerKyc? kyc) {
    if (_hydrated || kyc == null) return;
    _hydrated = true;
    _selectedIdType = kyc.idType;
  }

  Future<void> _saveDetails(CustomerKyc? current) async {
    setState(() => _formError = null);
    if (!_formKey.currentState!.validate()) return;

    if (current?.status == CustomerKycStatus.verified) {
      final confirmed = await showDialog<bool>(
        context: context,
        builder: (dialogContext) => AlertDialog(
          title: Text(
            'Reset verification?',
            style: AppTextStyles.heading(fontSize: 20),
          ),
          content: Text(
            'Changing your ID details while verified resets your KYC status to Draft until reviewed again.',
            style: AppTextStyles.body(),
          ),
          actions: [
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(false),
              child: const Text('Cancel'),
            ),
            TextButton(
              onPressed: () => Navigator.of(dialogContext).pop(true),
              child: const Text('Continue'),
            ),
          ],
        ),
      );
      if (confirmed != true) return;
    }

    setState(() => _saving = true);
    try {
      await ref.read(complianceRepositoryProvider).saveMyKyc(
            idType: _selectedIdType,
            idNumber: _idNumberController.text.trim(),
          );
      _idNumberController.clear();
      ref.invalidate(customerKycProvider);
      ref.invalidate(dueDiligenceStatusProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(content: Text('Identity details saved.')),
        );
      }
    } on AppFailure catch (f) {
      if (mounted) setState(() => _formError = f.message);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  Future<PickedKycFile?> _pickDefault(CustomerKycDocumentType type) async {
    final source = await showModalBottomSheet<String>(
      context: context,
      backgroundColor: AppColors.card,
      builder: (sheetContext) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading:
                  const Icon(Icons.camera_alt_outlined, color: AppColors.oxblood),
              title: Text('Take photo', style: AppTextStyles.body()),
              onTap: () => Navigator.of(sheetContext).pop('camera'),
            ),
            ListTile(
              leading: const Icon(
                Icons.photo_library_outlined,
                color: AppColors.oxblood,
              ),
              title: Text('Choose from gallery', style: AppTextStyles.body()),
              onTap: () => Navigator.of(sheetContext).pop('gallery'),
            ),
            if (type == CustomerKycDocumentType.idDocument)
              ListTile(
                leading: const Icon(
                  Icons.picture_as_pdf_outlined,
                  color: AppColors.oxblood,
                ),
                title: Text('Choose PDF file', style: AppTextStyles.body()),
                onTap: () => Navigator.of(sheetContext).pop('pdf'),
              ),
          ],
        ),
      ),
    );
    if (source == null) return null;

    if (source == 'pdf') {
      final result = await FilePicker.platform.pickFiles(
        type: FileType.custom,
        allowedExtensions: const ['pdf'],
        withData: true,
      );
      final file = result?.files.firstOrNull;
      if (file == null || file.bytes == null) return null;
      return PickedKycFile(
        bytes: file.bytes!,
        contentType: 'application/pdf',
        fileName: file.name,
      );
    }

    final xFile = await _imagePicker.pickImage(
      source: source == 'camera' ? ImageSource.camera : ImageSource.gallery,
      imageQuality: 85,
      maxWidth: 1600,
    );
    if (xFile == null) return null;
    final bytes = await xFile.readAsBytes();
    final lower = xFile.name.toLowerCase();
    final contentType = lower.endsWith('.png')
        ? 'image/png'
        : lower.endsWith('.webp')
            ? 'image/webp'
            : 'image/jpeg';
    return PickedKycFile(
      bytes: bytes,
      contentType: contentType,
      fileName: xFile.name,
    );
  }

  Future<void> _uploadDocument(CustomerKycDocumentType type) async {
    setState(() => _formError = null);
    final picked = await (widget.filePicker != null
        ? widget.filePicker!(type)
        : _pickDefault(type));
    if (picked == null || !mounted) return;

    setState(() => _uploadingType = type);
    try {
      final repo = ref.read(complianceRepositoryProvider);
      final ticket = await repo.requestMyKycDocumentUpload(
        type: type,
        contentType: picked.contentType,
      );
      await repo.uploadBytesToPresignedUrl(
        uploadUrl: ticket.uploadUrl,
        bytes: picked.bytes,
        contentType: picked.contentType,
      );
      ref.invalidate(customerKycProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          SnackBar(content: Text('${type.label} uploaded.')),
        );
      }
    } on AppFailure catch (f) {
      if (mounted) setState(() => _formError = f.message);
    } finally {
      if (mounted) setState(() => _uploadingType = null);
    }
  }

  Future<void> _deleteDocument(CustomerKycDocument doc) async {
    setState(() {
      _formError = null;
      _deletingDocId = doc.documentId;
    });
    try {
      await ref
          .read(complianceRepositoryProvider)
          .deleteMyKycDocument(doc.documentId);
      ref.invalidate(customerKycProvider);
    } on AppFailure catch (f) {
      if (mounted) setState(() => _formError = f.message);
    } finally {
      if (mounted) setState(() => _deletingDocId = null);
    }
  }

  Future<void> _submitForReview() async {
    setState(() {
      _formError = null;
      _submitting = true;
    });
    try {
      await ref.read(complianceRepositoryProvider).submitMyKyc();
      ref.invalidate(customerKycProvider);
      ref.invalidate(dueDiligenceStatusProvider);
      if (mounted) {
        ScaffoldMessenger.of(context).showSnackBar(
          const SnackBar(
            content: Text('KYC submitted. Our team will review it shortly.'),
          ),
        );
      }
    } on AppFailure catch (f) {
      if (mounted) setState(() => _formError = f.message);
    } finally {
      if (mounted) setState(() => _submitting = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final kycAsync = ref.watch(customerKycProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Identity Verification (KYC)')),
      body: kycAsync.when(
        loading: () => const RingTLoadingView(
          message: 'Loading your verification status...',
        ),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(customerKycProvider),
        ),
        data: (kyc) {
          _hydrateFromKyc(kyc);
          final canEditDetails = kyc == null || kyc.canEditDetails;
          final canEditDocs = kyc != null && kyc.canEditDocuments;

          return SafeArea(
            child: RefreshIndicator(
              onRefresh: () async => ref.invalidate(customerKycProvider),
              child: SingleChildScrollView(
                physics: const AlwaysScrollableScrollPhysics(),
                padding: const EdgeInsets.fromLTRB(20, 20, 20, 72),
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    _StatusBanner(kyc: kyc),
                    const SizedBox(height: 16),
                    if (_formError != null) ...[
                      ErrorBanner(message: _formError!),
                      const SizedBox(height: 16),
                    ],
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(16),
                        child: Form(
                          key: _formKey,
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.stretch,
                            children: [
                              Text(
                                '1. Identity details',
                                style: AppTextStyles.heading(fontSize: 18),
                              ),
                              const SizedBox(height: 6),
                              Text(
                                'Optional for now. Verifying your ID upgrades your account trust level.',
                                style: AppTextStyles.body(
                                  fontSize: 13,
                                  color: AppColors.muted,
                                ),
                              ),
                              const SizedBox(height: 14),
                              DropdownButtonFormField<CustomerIdType>(
                                key: ValueKey('kyc_id_type_${_selectedIdType.apiValue}'),
                                initialValue: _selectedIdType,
                                decoration: const InputDecoration(
                                  labelText: 'ID Type',
                                  border: OutlineInputBorder(),
                                ),
                                items: CustomerIdType.values
                                    .map(
                                      (t) => DropdownMenuItem(
                                        value: t,
                                        child: Text(t.label),
                                      ),
                                    )
                                    .toList(),
                                onChanged: canEditDetails && !_saving
                                    ? (value) {
                                        if (value != null) {
                                          setState(() => _selectedIdType = value);
                                        }
                                      }
                                    : null,
                              ),
                              const SizedBox(height: 14),
                              if (kyc != null) ...[
                                Text(
                                  'Saved ID number: ${kyc.maskedIdNumber}',
                                  style: AppTextStyles.label(
                                    color: AppColors.ink,
                                  ),
                                ),
                                const SizedBox(height: 8),
                              ],
                              TailorFitTextField(
                                key: const Key('kyc_id_number_field'),
                                controller: _idNumberController,
                                label: kyc == null
                                    ? 'ID number'
                                    : 'New ID number (to update)',
                                hint: 'Enter your ID number',
                                enabled: canEditDetails && !_saving,
                                maxLength: 40,
                                validator: (value) {
                                  final cleaned = (value ?? '')
                                      .replaceAll(RegExp(r'[\s\-/]'), '');
                                  if (cleaned.length < 4 || cleaned.length > 40) {
                                    return 'Enter a valid ID number (4 to 40 letters or digits).';
                                  }
                                  return null;
                                },
                              ),
                              const SizedBox(height: 12),
                              TailorFitPrimaryButton(
                                key: const Key('kyc_save_details_button'),
                                label: kyc == null
                                    ? 'Save ID details'
                                    : 'Update ID details',
                                isLoading: _saving,
                                onPressed: canEditDetails && !_saving
                                    ? () => _saveDetails(kyc)
                                    : null,
                              ),
                            ],
                          ),
                        ),
                      ),
                    ),
                    const SizedBox(height: 16),
                    Card(
                      child: Padding(
                        padding: const EdgeInsets.all(16),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            Text(
                              '2. Upload documents',
                              style: AppTextStyles.heading(fontSize: 18),
                            ),
                            const SizedBox(height: 6),
                            Text(
                              kyc == null
                                  ? 'Save your ID details above first, then upload a clear photo or PDF of your ID.'
                                  : 'Documents are private and reviewed only by TailorFit admins.',
                              style: AppTextStyles.body(
                                fontSize: 13,
                                color: AppColors.muted,
                              ),
                            ),
                            const SizedBox(height: 14),
                            _DocumentSlotRow(
                              type: CustomerKycDocumentType.idDocument,
                              requiredSlot: true,
                              document: kyc?.documentOf(
                                CustomerKycDocumentType.idDocument,
                              ),
                              enabled: canEditDocs,
                              isUploading: _uploadingType ==
                                  CustomerKycDocumentType.idDocument,
                              deletingDocId: _deletingDocId,
                              onUpload: () => _uploadDocument(
                                CustomerKycDocumentType.idDocument,
                              ),
                              onDelete: _deleteDocument,
                            ),
                            const Divider(height: 24, color: AppColors.border),
                            _DocumentSlotRow(
                              type: CustomerKycDocumentType.selfie,
                              requiredSlot: false,
                              document: kyc?.documentOf(
                                CustomerKycDocumentType.selfie,
                              ),
                              enabled: canEditDocs,
                              isUploading: _uploadingType ==
                                  CustomerKycDocumentType.selfie,
                              deletingDocId: _deletingDocId,
                              onUpload: () => _uploadDocument(
                                CustomerKycDocumentType.selfie,
                              ),
                              onDelete: _deleteDocument,
                            ),
                          ],
                        ),
                      ),
                    ),
                    if (kyc != null && kyc.canEditDocuments) ...[
                      const SizedBox(height: 20),
                      TailorFitPrimaryButton(
                        key: const Key('kyc_submit_button'),
                        label: kyc.status == CustomerKycStatus.rejected
                            ? 'Resubmit for review'
                            : 'Submit for review',
                        isLoading: _submitting,
                        onPressed: kyc.canSubmit && !_submitting
                            ? _submitForReview
                            : null,
                      ),
                      if (!kyc.canSubmit) ...[
                        const SizedBox(height: 8),
                        Text(
                          'Upload your Government ID document to enable submission.',
                          style: AppTextStyles.body(
                            fontSize: 12.5,
                            color: AppColors.muted,
                          ),
                          textAlign: TextAlign.center,
                        ),
                      ],
                    ],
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

class _StatusBanner extends StatelessWidget {
  final CustomerKyc? kyc;

  const _StatusBanner({required this.kyc});

  @override
  Widget build(BuildContext context) {
    final status = kyc?.status;
    late final Color accent;
    late final Color surface;
    late final IconData icon;
    late final String title;
    late final String subtitle;

    if (status == null) {
      accent = AppColors.oxblood;
      surface = AppColors.card;
      icon = Icons.verified_user_outlined;
      title = 'Not started';
      subtitle =
          'Verify your identity with a government ID to reach Verified status.';
    } else {
      switch (status) {
        case CustomerKycStatus.draft:
          accent = AppColors.gold;
          surface = AppColors.card;
          icon = Icons.edit_note_outlined;
          title = 'Draft';
          subtitle = 'Upload your Government ID and submit for admin review.';
        case CustomerKycStatus.pending:
          accent = AppColors.gold;
          surface = AppColors.card;
          icon = Icons.hourglass_top_rounded;
          title = 'Under review';
          subtitle =
              'Your documents have been received. We will notify you once reviewed.';
        case CustomerKycStatus.verified:
          accent = AppColors.success;
          surface = AppColors.card;
          icon = Icons.verified_rounded;
          title = 'Verified';
          subtitle = 'Your identity has been verified by TailorFit.';
        case CustomerKycStatus.rejected:
          accent = AppColors.error;
          surface = AppColors.errorSurface;
          icon = Icons.error_outline_rounded;
          title = 'Needs changes';
          subtitle = kyc?.rejectionReason?.isNotEmpty == true
              ? 'Reason: ${kyc!.rejectionReason!} Fix your details or document and resubmit.'
              : 'Your submission was not approved. Please fix and resubmit.';
      }
    }

    return Container(
      key: const Key('kyc_status_banner'),
      padding: const EdgeInsets.all(16),
      decoration: BoxDecoration(
        color: surface,
        borderRadius: BorderRadius.circular(14),
        border: Border.all(color: accent.withValues(alpha: 0.4)),
      ),
      child: Row(
        crossAxisAlignment: CrossAxisAlignment.start,
        children: [
          Icon(icon, color: accent, size: 28),
          const SizedBox(width: 12),
          Expanded(
            child: Column(
              crossAxisAlignment: CrossAxisAlignment.start,
              children: [
                Text(title, style: AppTextStyles.label(fontSize: 15, color: accent)),
                const SizedBox(height: 4),
                Text(
                  subtitle,
                  style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
                ),
              ],
            ),
          ),
        ],
      ),
    );
  }
}

class _DocumentSlotRow extends StatelessWidget {
  final CustomerKycDocumentType type;
  final bool requiredSlot;
  final CustomerKycDocument? document;
  final bool enabled;
  final bool isUploading;
  final String? deletingDocId;
  final VoidCallback onUpload;
  final void Function(CustomerKycDocument doc) onDelete;

  const _DocumentSlotRow({
    required this.type,
    required this.requiredSlot,
    required this.document,
    required this.enabled,
    required this.isUploading,
    required this.deletingDocId,
    required this.onUpload,
    required this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final uploaded = document != null;
    final isDeleting = uploaded && deletingDocId == document!.documentId;

    return Row(
      children: [
        Icon(
          uploaded ? Icons.check_circle_rounded : Icons.upload_file_outlined,
          color: uploaded ? AppColors.success : AppColors.muted,
        ),
        const SizedBox(width: 12),
        Expanded(
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Text(
                requiredSlot ? '${type.label} *' : type.label,
                style: AppTextStyles.label(fontSize: 14, color: AppColors.ink),
              ),
              const SizedBox(height: 2),
              Text(
                uploaded
                    ? 'Uploaded (${document!.contentType})'
                    : requiredSlot
                        ? 'Required — photo or PDF'
                        : 'Optional — clear selfie photo',
                style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
              ),
            ],
          ),
        ),
        if (isUploading || isDeleting)
          const SizedBox(
            width: 22,
            height: 22,
            child: CircularProgressIndicator(strokeWidth: 2),
          )
        else if (uploaded && enabled)
          TextButton(
            key: Key('kyc_remove_${type.apiValue}'),
            onPressed: () => onDelete(document!),
            child: Text(
              'Remove',
              style: AppTextStyles.label(color: AppColors.error),
            ),
          )
        else if (!uploaded)
          OutlinedButton(
            key: Key('kyc_upload_${type.apiValue}'),
            onPressed: enabled ? onUpload : null,
            child: const Text('Upload'),
          ),
      ],
    );
  }
}
