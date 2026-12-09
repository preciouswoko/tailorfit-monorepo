import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../../../core/errors/app_failure.dart';
import '../../../../shared/themes/app_colors.dart';
import '../../../../shared/themes/app_text_styles.dart';
import '../../../../shared/widgets/error_banner.dart';
import '../../../../shared/widgets/loading_overlay.dart';
import '../../../../shared/widgets/ring_t_loader.dart';
import '../../../../shared/widgets/state_views.dart';
import '../../../../shared/widgets/tailorfit_button.dart';
import '../../domain/entities/due_diligence.dart';
import '../state/compliance_provider.dart';

class GuarantorsPage extends ConsumerStatefulWidget {
  const GuarantorsPage({super.key});

  @override
  ConsumerState<GuarantorsPage> createState() => _GuarantorsPageState();
}

class _GuarantorsPageState extends ConsumerState<GuarantorsPage> {
  String? _deletingId;
  String? _actionError;

  Future<void> _confirmDelete(Guarantor guarantor) async {
    final confirmed = await showDialog<bool>(
      context: context,
      builder: (context) => AlertDialog(
        title: const Text('Remove guarantor?'),
        content: Text(
          'Remove ${guarantor.fullName} from your guarantors? You can add another guarantor in their place.',
        ),
        actions: [
          TextButton(
            onPressed: () => Navigator.of(context).pop(false),
            child: const Text('Cancel'),
          ),
          TextButton(
            onPressed: () => Navigator.of(context).pop(true),
            child: Text(
              'Remove',
              style: AppTextStyles.label(color: AppColors.error),
            ),
          ),
        ],
      ),
    );
    if (confirmed != true) return;

    setState(() {
      _deletingId = guarantor.id;
      _actionError = null;
    });
    try {
      await ref
          .read(complianceRepositoryProvider)
          .deleteGuarantor(guarantor.id);
      ref.invalidate(dueDiligenceStatusProvider);
    } on AppFailure catch (f) {
      if (mounted) setState(() => _actionError = f.message);
    } finally {
      if (mounted) setState(() => _deletingId = null);
    }
  }

  @override
  Widget build(BuildContext context) {
    final statusAsync = ref.watch(dueDiligenceStatusProvider);

    return Scaffold(
      appBar: AppBar(title: const Text('Guarantors')),
      body: statusAsync.when(
        loading: () => const RingTLoadingView(message: 'Loading guarantors...'),
        error: (err, _) => ErrorStateView(
          error: err,
          onRetry: () => ref.invalidate(dueDiligenceStatusProvider),
        ),
        data: (status) {
          final isRider = status.role.toLowerCase() == 'rider';
          return RefreshIndicator(
            color: AppColors.oxblood,
            onRefresh: () async {
              ref.invalidate(dueDiligenceStatusProvider);
              await ref.read(dueDiligenceStatusProvider.future);
            },
            child: ListView(
              padding: const EdgeInsets.all(20),
              children: [
                if (isRider && !status.canRiderGoOnline) ...[
                  Container(
                    padding: const EdgeInsets.all(14),
                    decoration: BoxDecoration(
                      color: AppColors.oxblood,
                      borderRadius: BorderRadius.circular(14),
                    ),
                    child: Row(
                      crossAxisAlignment: CrossAxisAlignment.start,
                      children: [
                        const Icon(
                          Icons.info_outline,
                          color: AppColors.champagne,
                          size: 22,
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: Column(
                            crossAxisAlignment: CrossAxisAlignment.start,
                            children: [
                              Text(
                                'Guarantor verification required to go online',
                                style: AppTextStyles.label(
                                  color: AppColors.champagne,
                                  fontWeight: FontWeight.w700,
                                ),
                              ),
                              const SizedBox(height: 4),
                              Text(
                                'Riders cannot go online until 2 guarantors are submitted and at least one is Verified by TailorFit.',
                                style: AppTextStyles.body(
                                  fontSize: 13,
                                  color: AppColors.ivory,
                                ),
                              ),
                            ],
                          ),
                        ),
                      ],
                    ),
                  ),
                  const SizedBox(height: 16),
                ],
                Text(
                  'Your guarantors (${status.guarantors.length}/${Guarantor.maxPerUser})',
                  style: AppTextStyles.heading(fontSize: 22),
                ),
                const SizedBox(height: 6),
                Text(
                  'You can add up to 2 guarantors. Pending or Rejected guarantors can be edited or removed; Verified guarantors are locked.',
                  style: AppTextStyles.body(
                    fontSize: 13,
                    color: AppColors.muted,
                  ),
                ),
                if (_actionError != null) ...[
                  const SizedBox(height: 12),
                  ErrorBanner(message: _actionError!),
                ],
                const SizedBox(height: 16),
                if (status.guarantors.isEmpty)
                  Card(
                    child: Padding(
                      padding: const EdgeInsets.all(20),
                      child: Text(
                        'No guarantors added yet.',
                        style: AppTextStyles.body(color: AppColors.muted),
                        textAlign: TextAlign.center,
                      ),
                    ),
                  )
                else
                  for (final g in status.guarantors)
                    _GuarantorCard(
                      guarantor: g,
                      isDeleting: _deletingId == g.id,
                      onEdit: g.isEditableByUser
                          ? () =>
                              context.push('/profile/guarantors/form', extra: g)
                          : null,
                      onDelete:
                          g.isEditableByUser ? () => _confirmDelete(g) : null,
                    ),
                const SizedBox(height: 20),
                if (status.canAddGuarantor)
                  TailorFitPrimaryButton(
                    label: 'Add Guarantor',
                    onPressed: () => context.push('/profile/guarantors/form'),
                  ),
              ],
            ),
          );
        },
      ),
    );
  }
}

class _GuarantorCard extends StatelessWidget {
  final Guarantor guarantor;
  final bool isDeleting;
  final VoidCallback? onEdit;
  final VoidCallback? onDelete;

  const _GuarantorCard({
    required this.guarantor,
    required this.isDeleting,
    this.onEdit,
    this.onDelete,
  });

  @override
  Widget build(BuildContext context) {
    final badgeColor = switch (guarantor.status) {
      GuarantorStatus.verified => AppColors.success,
      GuarantorStatus.rejected => AppColors.error,
      GuarantorStatus.pending => AppColors.gold,
    };

    return Card(
      margin: const EdgeInsets.only(bottom: 12),
      child: Padding(
        padding: const EdgeInsets.all(16),
        child: Column(
          crossAxisAlignment: CrossAxisAlignment.start,
          children: [
            Row(
              children: [
                Expanded(
                  child: Text(
                    guarantor.fullName,
                    style: AppTextStyles.body(
                      fontSize: 16,
                      fontWeight: FontWeight.w600,
                    ),
                  ),
                ),
                Container(
                  padding:
                      const EdgeInsets.symmetric(horizontal: 10, vertical: 4),
                  decoration: BoxDecoration(
                    color: badgeColor.withValues(alpha: 0.14),
                    borderRadius: BorderRadius.circular(12),
                  ),
                  child: Text(
                    guarantor.status.apiValue,
                    style: AppTextStyles.label(
                      fontSize: 12,
                      color: badgeColor,
                      fontWeight: FontWeight.w700,
                    ),
                  ),
                ),
              ],
            ),
            const SizedBox(height: 6),
            Text(
              '${guarantor.relationship} • ${guarantor.occupation}',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.muted),
            ),
            const SizedBox(height: 4),
            Text(
              '${guarantor.phoneNumber} • ${guarantor.idType.apiValue} (${guarantor.idNumber})',
              style: AppTextStyles.body(fontSize: 13, color: AppColors.ink),
            ),
            if (guarantor.status == GuarantorStatus.rejected &&
                guarantor.rejectionReason?.isNotEmpty == true) ...[
              const SizedBox(height: 10),
              ErrorBanner(
                message: 'Rejection reason: ${guarantor.rejectionReason!}',
              ),
            ],
            const SizedBox(height: 12),
            if (guarantor.isEditableByUser)
              Row(
                mainAxisAlignment: MainAxisAlignment.end,
                children: [
                  TextButton.icon(
                    onPressed: isDeleting ? null : onEdit,
                    icon: const Icon(Icons.edit_outlined, size: 18),
                    label: const Text('Edit'),
                  ),
                  const SizedBox(width: 8),
                  TextButton.icon(
                    onPressed: isDeleting ? null : onDelete,
                    icon: isDeleting
                        ? const RingTLoader(size: 16, darkSurface: false)
                        : const Icon(
                            Icons.delete_outline,
                            size: 18,
                            color: AppColors.error,
                          ),
                    label: Text(
                      'Remove',
                      style: AppTextStyles.label(color: AppColors.error),
                    ),
                  ),
                ],
              )
            else
              Text(
                'Verified guarantors cannot be changed or removed here. Contact support for changes.',
                style: AppTextStyles.body(fontSize: 12, color: AppColors.muted),
              ),
          ],
        ),
      ),
    );
  }
}
