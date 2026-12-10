import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../domain/entities/tailor_studio_entities.dart';
import '../state/tailor_studio_providers.dart';
import '../widgets/verification_status_banner.dart';

class TailorKycPage extends ConsumerStatefulWidget {
  const TailorKycPage({super.key});

  @override
  ConsumerState<TailorKycPage> createState() => _TailorKycPageState();
}

class _TailorKycPageState extends ConsumerState<TailorKycPage> {
  bool _busy = false;
  String _busyMessage = 'Uploading document…';
  String? _submitError;

  Future<void> _uploadDocument(KycDocumentType type) async {
    final choice = await showModalBottomSheet<String>(
      context: context,
      builder: (ctx) => SafeArea(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            ListTile(
              leading: const Icon(Icons.photo_camera_outlined),
              title: const Text('Take a photo'),
              onTap: () => Navigator.of(ctx).pop('camera'),
            ),
            ListTile(
              leading: const Icon(Icons.photo_library_outlined),
              title: const Text('Choose photo from gallery'),
              onTap: () => Navigator.of(ctx).pop('gallery'),
            ),
            ListTile(
              leading: const Icon(Icons.picture_as_pdf_outlined),
              title: const Text('Upload PDF document'),
              onTap: () => Navigator.of(ctx).pop('pdf'),
            ),
          ],
        ),
      ),
    );
    if (choice == null || !mounted) return;

    try {
      final picker = ref.read(studioFilePickerServiceProvider);
      final PickedUploadFile? picked;
      if (choice == 'pdf') {
        picked = await picker.pickKycPdf();
      } else {
        picked = await picker.pickImage(
          fromCamera: choice == 'camera',
          allowWebp:
              false, // KYC accepts image/jpeg, image/png, application/pdf
        );
      }
      if (picked == null || !mounted) return;

      setState(() {
        _busy = true;
        _busyMessage = 'Uploading ${type.displayName}…';
        _submitError = null;
      });
      await ref.read(tailorStudioRepositoryProvider).uploadKycDocument(
            type: type,
            file: picked,
          );
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text('${type.displayName} uploaded.')),
      );
    } on ConflictFailure catch (e) {
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _deleteDocument(KycDocument doc) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (ctx) => AlertDialog(
        title: Text(
          'Remove ${doc.type.displayName}?',
          style: AppTextStyles.heading(fontSize: 20),
        ),
        content: const Text(
          'This document will be permanently removed from your KYC submission.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(ctx).pop(false),
            child: const Text('Cancel'),
          ),
          ElevatedButton(
            style: ElevatedButton.styleFrom(
              backgroundColor: AppColors.error,
              foregroundColor: Colors.white,
            ),
            onPressed: () => Navigator.of(ctx).pop(true),
            child: const Text('Remove'),
          ),
        ],
      ),
    );
    if (confirmed != true || !mounted) return;

    setState(() {
      _busy = true;
      _busyMessage = 'Removing document…';
      _submitError = null;
    });
    try {
      await ref
          .read(tailorStudioRepositoryProvider)
          .deleteKycDocument(doc.documentId);
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(content: Text('Document removed.')),
      );
    } on ConflictFailure catch (e) {
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } on AppFailure catch (e) {
      if (!mounted) return;
      ScaffoldMessenger.of(context).showSnackBar(
        SnackBar(content: Text(e.message)),
      );
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _submitForReview() async {
    setState(() {
      _busy = true;
      _busyMessage = 'Submitting for verification…';
      _submitError = null;
    });
    try {
      await ref.read(tailorStudioRepositoryProvider).submitKyc();
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      ScaffoldMessenger.of(context).showSnackBar(
        const SnackBar(
          content:
              Text('Submitted for review. We will notify you once checked.'),
        ),
      );
    } on ValidationFailure catch (e) {
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      setState(() => _submitError = e.message);
    } on ConflictFailure catch (e) {
      if (!mounted) return;
      ref.invalidate(tailorProfileProvider);
      setState(() => _submitError = e.message);
    } on AppFailure catch (e) {
      if (!mounted) return;
      setState(() => _submitError = e.message);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final profileAsync = ref.watch(tailorProfileProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('KYC & Verification')),
      body: LoadingOverlay(
        isLoading: _busy,
        message: _busyMessage,
        child: profileAsync.when(
          loading: () => const RingTLoadingView(
            message: 'Loading verification details…',
          ),
          error: (err, _) => ErrorStateView(
            error: err,
            onRetry: () => ref.invalidate(tailorProfileProvider),
          ),
          data: (profile) {
            if (profile == null) {
              return const EmptyStateView(
                icon: Icons.storefront_outlined,
                title: 'Create your business profile first',
                message:
                    'Complete your business details before uploading KYC documents.',
              );
            }

            final canEdit = profile.status.canEditKyc;
            final missingSet = profile.missingKycDocuments.toSet();

            return RefreshIndicator(
              color: AppColors.oxblood,
              onRefresh: () async {
                ref.invalidate(tailorProfileProvider);
                await ref.read(tailorProfileProvider.future);
              },
              child: ListView(
                padding: const EdgeInsets.only(bottom: 32),
                children: [
                  VerificationStatusBanner(profile: profile),
                  Padding(
                    padding: const EdgeInsets.all(16),
                    child: Column(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        if (_submitError != null) ...[
                          Container(
                            key: const Key('kyc_submit_error_banner'),
                            width: double.infinity,
                            padding: const EdgeInsets.all(12),
                            decoration: BoxDecoration(
                              color: AppColors.error.withValues(alpha: 0.1),
                              borderRadius: BorderRadius.circular(12),
                              border: Border.all(
                                color: AppColors.error.withValues(alpha: 0.4),
                              ),
                            ),
                            child: Text(
                              _submitError!,
                              style: AppTextStyles.body(
                                color: AppColors.error,
                                fontSize: 13,
                              ),
                            ),
                          ),
                          const SizedBox(height: 16),
                        ],
                        _KycChecklistCard(missingTypes: missingSet),
                        const SizedBox(height: 16),
                        if (!canEdit)
                          Padding(
                            padding: const EdgeInsets.only(bottom: 12),
                            child: Text(
                              'Documents are locked while your verification status is ${profile.status.label}.',
                              style: AppTextStyles.body(
                                color: AppColors.muted,
                                fontSize: 13,
                              ),
                            ),
                          ),
                        for (final type in KycDocumentType.values) ...[
                          _KycDocumentSection(
                            type: type,
                            documents: profile.documentsOfType(type),
                            canEdit: canEdit,
                            onUpload: () => _uploadDocument(type),
                            onDelete: _deleteDocument,
                          ),
                          const SizedBox(height: 12),
                        ],
                        if (canEdit) ...[
                          const SizedBox(height: 8),
                          SizedBox(
                            width: double.infinity,
                            child: ElevatedButton(
                              key: const Key('submit_kyc_button'),
                              onPressed: profile.canSubmitForReview
                                  ? _submitForReview
                                  : null,
                              child: const Text('Submit for review'),
                            ),
                          ),
                          if (!profile.canSubmitForReview)
                            Padding(
                              padding: const EdgeInsets.only(top: 8),
                              child: Text(
                                'Upload all required items in the checklist above to enable submission.',
                                style: AppTextStyles.body(
                                  color: AppColors.muted,
                                  fontSize: 12.5,
                                ),
                              ),
                            ),
                        ],
                      ],
                    ),
                  ),
                ],
              ),
            );
          },
        ),
      ),
    );
  }
}

class _KycChecklistCard extends StatelessWidget {
  final Set<KycDocumentType> missingTypes;

  const _KycChecklistCard({required this.missingTypes});

  @override
  Widget build(BuildContext context) {
    final requiredTypes = KycDocumentType.values
        .where((t) => t.requiredForSubmit)
        .toList(growable: false);

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Text(
              'Submission Checklist',
              style: AppTextStyles.heading(fontSize: 18),
            ),
            const SizedBox(height: 6),
            Text(
              'Government ID and Portfolio are required. Business Registration is optional.',
              style: AppTextStyles.body(color: AppColors.muted, fontSize: 12.5),
            ),
            const SizedBox(height: 12),
            for (final type in requiredTypes)
              Padding(
                padding: const EdgeInsets.only(bottom: 8),
                child: Row(
                  children: [
                    Icon(
                      missingTypes.contains(type)
                          ? Icons.radio_button_unchecked
                          : Icons.check_circle_rounded,
                      size: 20,
                      color: missingTypes.contains(type)
                          ? AppColors.gold
                          : AppColors.success,
                    ),
                    const SizedBox(width: 10),
                    Expanded(
                      child: Text(
                        type.displayName,
                        style: AppTextStyles.body(
                          fontWeight: FontWeight.w600,
                          fontSize: 14,
                        ),
                      ),
                    ),
                    Text(
                      missingTypes.contains(type) ? 'Required' : 'Uploaded',
                      style: AppTextStyles.label(
                        fontSize: 12,
                        color: missingTypes.contains(type)
                            ? AppColors.gold
                            : AppColors.success,
                      ),
                    ),
                  ],
                ),
              ),
          ],
        ),
      ),
    );
  }
}

class _KycDocumentSection extends StatelessWidget {
  final KycDocumentType type;
  final List<KycDocument> documents;
  final bool canEdit;
  final VoidCallback onUpload;
  final ValueChanged<KycDocument> onDelete;

  const _KycDocumentSection({
    required this.type,
    required this.documents,
    required this.canEdit,
    required this.onUpload,
    required this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final reachedLimit = documents.length >= type.maxCount;

    return Card(
      child: Padding(
        padding: const EdgeInsets.all(14),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Column(
                    crossAxisAlignment: CrossAxisAlignment.start,
                    children: [
                      Text(
                        '${type.displayName} (${documents.length}/${type.maxCount})',
                        style: AppTextStyles.heading(fontSize: 16),
                      ),
                      const SizedBox(height: 2),
                      Text(
                        type.helperText,
                        style: AppTextStyles.body(
                          color: AppColors.muted,
                          fontSize: 12.5,
                        ),
                      ),
                    ],
                  ),
                ),
                if (canEdit)
                  OutlinedButton.icon(
                    key: Key('upload_kyc_${type.apiValue}'),
                    onPressed: reachedLimit ? null : onUpload,
                    icon: const Icon(Icons.upload_file_outlined, size: 18),
                    label: const Text('Add'),
                  ),
              ],
            ),
            if (documents.isNotEmpty) ...[
              const Divider(height: 20),
              for (final doc in documents)
                ListTile(
                  contentPadding: EdgeInsets.zero,
                  leading: Icon(
                    doc.isPdf
                        ? Icons.picture_as_pdf_outlined
                        : Icons.image_outlined,
                    color: AppColors.oxblood,
                  ),
                  title: Text(
                    doc.isPdf ? 'PDF document' : 'Image (${doc.contentType})',
                    style: AppTextStyles.body(fontSize: 13.5),
                  ),
                  subtitle: Text(
                    'Uploaded ${doc.uploadedAtUtc.toLocal().toString().split('.').first}',
                    style: AppTextStyles.body(
                      color: AppColors.muted,
                      fontSize: 12,
                    ),
                  ),
                  trailing: canEdit
                      ? IconButton(
                          key: Key('delete_kyc_${doc.documentId}'),
                          tooltip: 'Remove document',
                          icon: const Icon(
                            Icons.delete_outline,
                            color: AppColors.error,
                          ),
                          onPressed: () => onDelete(doc),
                        )
                      : null,
                ),
            ],
          ],
        ),
      ),
    );
  }
}
